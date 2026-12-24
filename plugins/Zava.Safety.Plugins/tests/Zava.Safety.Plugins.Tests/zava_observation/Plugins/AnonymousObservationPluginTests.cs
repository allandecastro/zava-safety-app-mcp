namespace Zava.Safety.Plugins.Tests.zava_observation.Plugins
{
    using System;
    using System.Linq;
    using Microsoft.Xrm.Sdk;
    using Vela.Constants;
    using Vela.Steps;
    using Vela.Testing;
    using Xunit;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Plugins.zava_observation.Plugins;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Acceptance tests of <see cref="AnonymousObservationPlugin"/> (OBS-002) through <see cref="PluginPipeline"/>:
    /// the registration (Create, PostOperation, Sync, filter on zava_anonymous, post-image) runs as on Dataverse.
    /// </summary>
    public sealed class AnonymousObservationPluginTests
    {
        private sealed class Scenario
        {
            public PluginPipeline Pipeline { get; set; }

            public Guid Reporter { get; set; }

            public zava_site Lyon { get; set; }

            public zava_site Rotterdam { get; set; }

            public Team LyonTeam { get; set; }

            public Team RotterdamTeam { get; set; }
        }

        private static Scenario Arrange(bool withLyonTeam = true)
        {
            var s = new Scenario
            {
                Reporter = Guid.NewGuid(),
                Lyon = ZavaData.NamedSite(ZavaData.Lyon),
                Rotterdam = ZavaData.NamedSite(ZavaData.Rotterdam),
                LyonTeam = ZavaData.OwnerTeam(ZavaData.Lyon + " team"),
                RotterdamTeam = ZavaData.OwnerTeam(ZavaData.Rotterdam + " team"),
            };
            s.Pipeline = PluginPipeline.Empty()
                .Register<AnonymousObservationPlugin>()
                .Register<ObservationOwnerWriteSpy>()
                .WithCurrentUser(s.Reporter)
                .Seed(s.Lyon, s.Rotterdam, s.RotterdamTeam);
            if (withLyonTeam)
            {
                s.Pipeline.Seed(s.LyonTeam);
            }

            return s;
        }

        private static zava_observation NewObservation(zava_site site, bool? anonymous)
        {
            var observation = new zava_observation { zava_name = "Forklift near the dock office" };
            if (site != null)
            {
                observation.zava_site = site.ToEntityReference();
            }

            if (anonymous.HasValue)
            {
                observation.zava_anonymous = anonymous;
            }

            return observation;
        }

        private static zava_observation[] Observations(Scenario s) =>
            s.Pipeline.GetAll(zava_observation.EntityLogicalNameValue).Select(e => e.ToEntity<zava_observation>()).ToArray();

        private static zava_observation Saved(Scenario s, Guid id) => Observations(s).Single(o => o.Id == id);

        private static void AssertOwnedBy(zava_observation observation, string logicalName, Guid id)
        {
            Assert.NotNull(observation.OwnerId);
            Assert.Equal(logicalName, observation.OwnerId.LogicalName);
            Assert.Equal(id, observation.OwnerId.Id);
        }

        private static int OwnerWrites(Scenario s) =>
            s.Pipeline.ExecutionLog.Count(r => r.PluginTypeName == typeof(ObservationOwnerWriteSpy).FullName && r.HandlerInvoked);

        private static void AssertRejectTraced(Scenario s, InvalidPluginExecutionException ex) =>
            Assert.Contains("ZAVA-REJECT " + ex.Message, s.Pipeline.Trace.Output);

        [Fact]
        [Trait("Case", "OBS-002/C1")]
        public void Fires_On_Create_PostOperation_Sync()
        {
            Scenario s = Arrange();

            s.Pipeline.Service.Create(NewObservation(s.Lyon, true));

            var run = Assert.Single(s.Pipeline.ExecutionLog, r => r.PluginTypeName == typeof(AnonymousObservationPlugin).FullName);
            Assert.Equal("Create", run.Message);
            Assert.Equal(PluginStages.PostOperation, run.Stage);
            Assert.Equal(ExecutionMode.Synchronous, run.Mode);
            Assert.True(run.HandlerInvoked);
        }

        [Fact]
        [Trait("Case", "OBS-002/C1")]
        public void Anonymous_Observation_Goes_To_The_Owner_Team_Of_Its_Site()
        {
            Scenario s = Arrange();

            Guid id = s.Pipeline.Service.Create(NewObservation(s.Lyon, true));

            AssertOwnedBy(Saved(s, id), Team.EntityLogicalNameValue, s.LyonTeam.Id);
            Assert.Equal(1, OwnerWrites(s));
        }

        [Fact]
        [Trait("Case", "OBS-002/C2")]
        public void Anonymous_Observation_Goes_To_Its_Own_Site_Team()
        {
            Scenario s = Arrange();

            Guid id = s.Pipeline.Service.Create(NewObservation(s.Rotterdam, true));

            AssertOwnedBy(Saved(s, id), Team.EntityLogicalNameValue, s.RotterdamTeam.Id);
        }

        [Fact]
        [Trait("Case", "OBS-002/C3")]
        public void Named_Observation_Stays_Owned_By_Its_Creator()
        {
            Scenario s = Arrange();

            Guid id = s.Pipeline.Service.Create(NewObservation(s.Lyon, false));

            var run = Assert.Single(s.Pipeline.ExecutionLog, r => r.PluginTypeName == typeof(AnonymousObservationPlugin).FullName);
            Assert.True(run.HandlerInvoked);
            AssertOwnedBy(Saved(s, id), "systemuser", s.Reporter);
            Assert.Equal(0, OwnerWrites(s));
        }

        [Fact]
        [Trait("Case", "OBS-002/C4")]
        public void Observation_Without_Anonymous_Does_Not_Fire()
        {
            Scenario s = Arrange();

            Guid id = s.Pipeline.Service.Create(NewObservation(s.Lyon, null));

            Assert.Empty(s.Pipeline.ExecutionLog);
            AssertOwnedBy(Saved(s, id), "systemuser", s.Reporter);
        }

        [Fact]
        [Trait("Case", "OBS-002/C5")]
        public void Anonymous_Observation_Already_Owned_By_The_Team_Is_Not_Written_Again()
        {
            Scenario s = Arrange();
            zava_observation observation = NewObservation(s.Lyon, true);
            observation.OwnerId = s.LyonTeam.ToEntityReference();

            Guid id = s.Pipeline.Service.Create(observation);

            var run = Assert.Single(s.Pipeline.ExecutionLog, r => r.PluginTypeName == typeof(AnonymousObservationPlugin).FullName);
            Assert.True(run.HandlerInvoked);
            AssertOwnedBy(Saved(s, id), Team.EntityLogicalNameValue, s.LyonTeam.Id);
            Assert.Equal(0, OwnerWrites(s));
        }

        [Fact]
        [Trait("Case", "OBS-002/C6")]
        public void Anonymous_Observation_At_A_Site_Without_Team_Is_Refused_And_Not_Saved()
        {
            Scenario s = Arrange(withLyonTeam: false);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Create(NewObservation(s.Lyon, true)));

            Assert.Contains("'Zava Lyon team'", ex.Message);
            AssertRejectTraced(s, ex);
            Assert.Empty(Observations(s));
        }

        [Fact]
        [Trait("Case", "OBS-002/C7")]
        public void Anonymous_Observation_Without_Site_Is_Refused_And_Not_Saved()
        {
            Scenario s = Arrange();

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Create(NewObservation(null, true)));

            Assert.Contains("site", ex.Message);
            AssertRejectTraced(s, ex);
            Assert.Empty(Observations(s));
        }

        [Fact]
        [Trait("Case", "OBS-002/C8")]
        public void Field_Worker_Anonymous_Observation_Goes_To_The_Site_Team()
        {
            Scenario s = Arrange();
            Guid businessUnit = Guid.NewGuid();
            s.Pipeline.WithSecurity(sec => sec
                .BusinessUnit(businessUnit)
                .Role(Roles.ZavaFieldWorkerName, Roles.ZavaFieldWorkerId, Roles.ZavaFieldWorker)
                .User(s.Reporter, businessUnit, Roles.ZavaFieldWorkerName));

            Guid id = s.Pipeline.Service.Create(NewObservation(s.Lyon, true));

            AssertOwnedBy(Saved(s, id), Team.EntityLogicalNameValue, s.LyonTeam.Id);
        }

        [Fact]
        [Trait("Case", "OBS-002/C9")]
        public void The_Stored_Site_Name_Decides_Not_The_Lookup_Name_Sent()
        {
            Scenario s = Arrange();
            zava_observation observation = NewObservation(s.Lyon, true);
            observation.zava_site = new EntityReference(zava_site.EntityLogicalNameValue, s.Lyon.Id) { Name = ZavaData.Rotterdam };

            Guid id = s.Pipeline.Service.Create(observation);

            AssertOwnedBy(Saved(s, id), Team.EntityLogicalNameValue, s.LyonTeam.Id);
        }
    }
}
