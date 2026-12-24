namespace Zava.Safety.Plugins.Tests.zava_observation.Plugins
{
    using System;
    using System.Linq;
    using Microsoft.Xrm.Sdk;
    using Vela.Constants;
    using Vela.Testing;
    using Xunit;
    using Zava.Safety.Plugins.GlobalCustomApis;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Plugins.zava_correctiveaction.Plugins;
    using Zava.Safety.Plugins.zava_observation.Plugins;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Acceptance tests of OBS-005 (an observation is closed with its last open corrective action, and only then) and
    /// OBS-006/C3 (a Good practice goes from New to Closed), through <see cref="PluginPipeline"/> with both table
    /// classes registered (<see cref="AnonymousObservationPlugin"/>, <see cref="CorrectiveActionRulesPlugin"/>).
    /// </summary>
    public sealed class ObservationClosureTests
    {
        private const string Note = "Replaced the seal.";

        private static readonly Guid Me = Guid.NewGuid();

        private sealed class Scenario
        {
            public PluginPipeline Pipeline { get; set; }

            public zava_site Site { get; set; }
        }

        private static Scenario Arrange()
        {
            zava_site site = ZavaData.Site(Guid.NewGuid());
            PluginPipeline pipeline = PluginPipeline.Empty()
                .WithCurrentUser(Me)
                .WithService<ICorrectiveActionAccessService>(new CorrectiveActionAccessFake())
                .Register<AnonymousObservationPlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Register<CompleteCorrectiveActionPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(site);
            return new Scenario { Pipeline = pipeline, Site = site };
        }

        private static zava_observation SeedObservation(Scenario s, zava_observation.zava_statusOptionSet status)
        {
            zava_observation observation = ZavaData.Observation(s.Site, status, 4, 3);
            s.Pipeline.Seed(observation);
            return observation;
        }

        private static zava_correctiveaction SeedAction(
            Scenario s,
            zava_observation observation,
            zava_correctiveaction.zava_statusOptionSet status = zava_correctiveaction.zava_statusOptionSet.Open)
        {
            zava_correctiveaction action = ZavaData.CorrectiveAction(observation, Me, 5, status: status, riskLevel: Zava_risklevel.High);
            if (status == zava_correctiveaction.zava_statusOptionSet.Done)
            {
                action.zava_completionnote = "Done earlier.";
                action.zava_completedon = DateTime.UtcNow.AddDays(-1);
            }

            s.Pipeline.Seed(action);
            return action;
        }

        private static zava_correctiveaction ToDone(Guid id) => new zava_correctiveaction
        {
            Id = id,
            zava_status = zava_correctiveaction.zava_statusOptionSet.Done,
            zava_completionnote = Note,
        };

        private static zava_observation.zava_statusOptionSet? StatusOf(PluginPipeline p, Guid observationId) =>
            p.GetAll(zava_observation.EntityLogicalNameValue).Single(e => e.Id == observationId).ToEntity<zava_observation>().zava_status;

        private static zava_correctiveaction SavedAction(PluginPipeline p, Guid id) =>
            p.GetAll(zava_correctiveaction.EntityLogicalNameValue).Single(e => e.Id == id).ToEntity<zava_correctiveaction>();

        private static InvalidPluginExecutionException Refused(PluginPipeline p, Action save)
        {
            var ex = Assert.Throws<InvalidPluginExecutionException>(save);
            Assert.Contains("ZAVA-REJECT " + ex.Message, p.Trace.Output);
            return ex;
        }

        private static string OpenActionsRefusal(int count) =>
            $"The observation cannot be closed: it still has {count} open corrective action(s). Complete them first.";

        // No step ran on zava_observation: the observation was not written.
        private static void AssertObservationNotWritten(PluginPipeline p) =>
            Assert.DoesNotContain(p.ExecutionLog, e => e.EntityLogicalName == zava_observation.EntityLogicalNameValue);

        [Fact]
        [Trait("Case", "OBS-005/C1")]
        public void The_Last_Open_Action_Done_Closes_A_Triaged_Observation_In_A_PostOperation_Sync_Step()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            zava_correctiveaction action = SeedAction(s, observation);

            s.Pipeline.Service.Update(ToDone(action.Id));

            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, StatusOf(s.Pipeline, observation.Id));
            PipelineExecutionEntry closing = Assert.Single(
                s.Pipeline.ExecutionLog,
                e => e.EntityLogicalName == zava_correctiveaction.EntityLogicalNameValue && e.Stage == PluginStages.PostOperation);
            Assert.Equal("Update", closing.Message);
            Assert.True(closing.HandlerInvoked);
            Assert.Equal("Synchronous", closing.Mode.ToString());

            // The closing update is a nested write on zava_observation (OBS-004 and the Closed guard see it).
            Assert.Contains(s.Pipeline.ExecutionLog, e => e.EntityLogicalName == zava_observation.EntityLogicalNameValue && e.Message == "Update" && e.Depth > 1);
        }

        [Fact]
        [Trait("Case", "OBS-005/C2")]
        public void Another_Open_Action_Keeps_The_Observation_Triaged_Until_It_Is_Done_Too()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            zava_correctiveaction first = SeedAction(s, observation);
            zava_correctiveaction second = SeedAction(s, observation);

            s.Pipeline.Service.Update(ToDone(first.Id));
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, StatusOf(s.Pipeline, observation.Id));

            s.Pipeline.Service.Update(ToDone(second.Id));
            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, StatusOf(s.Pipeline, observation.Id));
        }

        [Fact]
        [Trait("Case", "OBS-005/C3")]
        public void A_Done_Action_Does_Not_Keep_The_Observation_Open()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            SeedAction(s, observation, zava_correctiveaction.zava_statusOptionSet.Done);
            zava_correctiveaction open = SeedAction(s, observation);

            s.Pipeline.Service.Update(ToDone(open.Id));

            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, StatusOf(s.Pipeline, observation.Id));
        }

        [Fact]
        [Trait("Case", "OBS-005/C4")]
        public void The_Closing_Runs_As_System_When_The_Caller_Cannot_Write_The_Observation()
        {
            var org = new ZavaOrg();
            zava_observation observation = org.Observation(org.Lyon);
            zava_correctiveaction action = org.Action(observation, org.RootLead, org.RootBu, 5, "Fix the oil leak");
            PluginPipeline p = org.Pipeline(org.RootLead, out _)
                .Register<AnonymousObservationPlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(observation)
                .Seed(action);

            // Given: the root HSE lead cannot write the Lyon observation.
            Assert.ThrowsAny<Exception>(() => p.Service.Update(new zava_observation { Id = observation.Id, zava_name = "Renamed" }));

            p.Service.Update(ToDone(action.Id));

            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, SavedAction(p, action.Id).zava_status);
            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, StatusOf(p, observation.Id));
        }

        [Fact]
        [Trait("Case", "OBS-005/C5")]
        public void An_Open_Action_The_Caller_Cannot_Read_Keeps_The_Observation_Triaged()
        {
            var org = new ZavaOrg();
            zava_observation observation = org.Observation(org.Lyon);
            zava_correctiveaction readable = org.Action(observation, org.LyonLead, org.LyonBu, 5, "Fix the oil leak");
            zava_correctiveaction hidden = org.Action(observation, org.RootLead, org.RootBu, 5, "Train the team");
            PluginPipeline p = org.Pipeline(org.LyonSupervisor, out _)
                .Register<AnonymousObservationPlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(observation)
                .Seed(readable, hidden);

            p.Service.Update(ToDone(readable.Id));

            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, SavedAction(p, readable.Id).zava_status);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, StatusOf(p, observation.Id));
        }

        [Fact]
        [Trait("Case", "OBS-005/C6")]
        public void A_Duplicate_Observation_Is_Never_Touched()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Duplicate);
            zava_correctiveaction action = SeedAction(s, observation);

            s.Pipeline.Service.Update(ToDone(action.Id));

            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, StatusOf(s.Pipeline, observation.Id));
            AssertObservationNotWritten(s.Pipeline);
            Assert.Contains(s.Pipeline.ExecutionLog, e => e.Stage == PluginStages.PostOperation && e.HandlerInvoked);
        }

        [Fact]
        [Trait("Case", "OBS-005/C7")]
        public void An_Observation_Already_Closed_Is_Not_Written_Again()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Closed);
            zava_correctiveaction action = SeedAction(s, observation);

            s.Pipeline.Service.Update(ToDone(action.Id));

            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, StatusOf(s.Pipeline, observation.Id));
            AssertObservationNotWritten(s.Pipeline);
            Assert.Contains(s.Pipeline.ExecutionLog, e => e.Stage == PluginStages.PostOperation && e.HandlerInvoked);
        }

        [Fact]
        [Trait("Case", "OBS-005/C8")]
        public void A_New_Observation_Stays_New()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.New);
            zava_correctiveaction action = SeedAction(s, observation);

            s.Pipeline.Service.Update(ToDone(action.Id));

            Assert.Equal(zava_observation.zava_statusOptionSet.New, StatusOf(s.Pipeline, observation.Id));
            AssertObservationNotWritten(s.Pipeline);
            Assert.Contains(s.Pipeline.ExecutionLog, e => e.Stage == PluginStages.PostOperation && e.HandlerInvoked);
        }

        [Theory]
        [Trait("Case", "OBS-005/C9")]
        [InlineData(1)]
        [InlineData(2)]
        public void Closing_With_Open_Actions_Is_Refused_Naming_How_Many(int openActions)
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            SeedAction(s, observation, zava_correctiveaction.zava_statusOptionSet.Done);
            for (int i = 0; i < openActions; i++)
            {
                SeedAction(s, observation);
            }

            InvalidPluginExecutionException ex = Refused(s.Pipeline, () => s.Pipeline.Service.Update(
                new zava_observation { Id = observation.Id, zava_status = zava_observation.zava_statusOptionSet.Closed }));

            Assert.Equal(OpenActionsRefusal(openActions), ex.Message);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, StatusOf(s.Pipeline, observation.Id));
        }

        [Fact]
        [Trait("Case", "OBS-005/C9")]
        public void An_Open_Action_The_Caller_Cannot_Read_Still_Blocks_The_Closing()
        {
            var org = new ZavaOrg();
            zava_observation observation = org.Observation(org.Lyon);
            zava_correctiveaction hidden = org.Action(observation, org.RootLead, org.RootBu, 5, "Train the team");
            PluginPipeline p = org.Pipeline(org.LyonSupervisor, out _)
                .Register<AnonymousObservationPlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(observation)
                .Seed(hidden);

            InvalidPluginExecutionException ex = Refused(p, () => p.Service.Update(
                new zava_observation { Id = observation.Id, zava_status = zava_observation.zava_statusOptionSet.Closed }));

            Assert.Equal(OpenActionsRefusal(1), ex.Message);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, StatusOf(p, observation.Id));
        }

        [Theory]
        [Trait("Case", "OBS-005/C10")]
        [InlineData(true)]
        [InlineData(false)]
        public void Closing_Without_Open_Action_Is_Saved_By_The_PreOperation_Guard(bool withDoneActions)
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            if (withDoneActions)
            {
                SeedAction(s, observation, zava_correctiveaction.zava_statusOptionSet.Done);
                SeedAction(s, observation, zava_correctiveaction.zava_statusOptionSet.Done);
            }

            s.Pipeline.Service.Update(new zava_observation { Id = observation.Id, zava_status = zava_observation.zava_statusOptionSet.Closed });

            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, StatusOf(s.Pipeline, observation.Id));
            Assert.Contains("open corrective action", s.Pipeline.Trace.Output);
            Assert.All(
                s.Pipeline.ExecutionLog,
                e =>
                {
                    Assert.Equal("Update", e.Message);
                    Assert.Equal(PluginStages.PreOperation, e.Stage);
                });
        }

        [Theory]
        [Trait("Case", "OBS-005/C11")]
        [InlineData(zava_correctiveaction.zava_statusOptionSet.Open)]
        [InlineData(zava_correctiveaction.zava_statusOptionSet.Done)]
        public void An_Action_Cannot_Be_Created_On_A_Closed_Observation(zava_correctiveaction.zava_statusOptionSet status)
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Closed);
            var action = new zava_correctiveaction
            {
                zava_name = "Late action",
                zava_observation = observation.ToEntityReference(),
                zava_duedate = ZavaData.TodayUtc.AddDays(5),
                zava_status = status,
                zava_completionnote = status == zava_correctiveaction.zava_statusOptionSet.Done ? Note : null,
            };

            InvalidPluginExecutionException ex = Refused(s.Pipeline, () => s.Pipeline.Service.Create(action));

            Assert.Equal("A corrective action cannot be added to a Closed observation.", ex.Message);
            Assert.Empty(s.Pipeline.GetAll(zava_correctiveaction.EntityLogicalNameValue));
        }

        [Fact]
        [Trait("Case", "OBS-005/C11")]
        public void An_Action_Can_Be_Created_On_A_Triaged_Observation()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);

            s.Pipeline.Service.Create(new zava_correctiveaction
            {
                zava_name = "Extra action",
                zava_observation = observation.ToEntityReference(),
                zava_duedate = ZavaData.TodayUtc.AddDays(5),
            });

            Assert.Single(s.Pipeline.GetAll(zava_correctiveaction.EntityLogicalNameValue));
        }

        [Fact]
        [Trait("Case", "OBS-005/C12")]
        public void A_Done_Action_Of_A_Closed_Observation_Cannot_Be_Reopened()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Closed);
            zava_correctiveaction action = SeedAction(s, observation, zava_correctiveaction.zava_statusOptionSet.Done);

            InvalidPluginExecutionException ex = Refused(s.Pipeline, () => s.Pipeline.Service.Update(
                new zava_correctiveaction { Id = action.Id, zava_status = zava_correctiveaction.zava_statusOptionSet.Open }));

            Assert.Equal("This corrective action cannot be reopened: its observation is Closed.", ex.Message);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, SavedAction(s.Pipeline, action.Id).zava_status);
        }

        [Fact]
        [Trait("Case", "OBS-005/C12")]
        public void The_Note_Of_A_Done_Action_Of_A_Closed_Observation_Can_Still_Be_Edited()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Closed);
            zava_correctiveaction action = SeedAction(s, observation, zava_correctiveaction.zava_statusOptionSet.Done);

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_completionnote = "Seal and gasket replaced." });

            zava_correctiveaction saved = SavedAction(s.Pipeline, action.Id);
            Assert.Equal("Seal and gasket replaced.", saved.zava_completionnote);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, saved.zava_status);
        }

        [Fact]
        [Trait("Case", "OBS-005/C13")]
        public void An_Open_Action_Cannot_Be_Moved_Onto_A_Closed_Observation()
        {
            Scenario s = Arrange();
            zava_observation triaged = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            zava_observation closed = SeedObservation(s, zava_observation.zava_statusOptionSet.Closed);
            zava_correctiveaction action = SeedAction(s, triaged);

            InvalidPluginExecutionException ex = Refused(s.Pipeline, () => s.Pipeline.Service.Update(
                new zava_correctiveaction { Id = action.Id, zava_observation = closed.ToEntityReference() }));

            Assert.Equal("An Open corrective action cannot be moved to a Closed observation.", ex.Message);
            Assert.Equal(triaged.Id, SavedAction(s.Pipeline, action.Id).zava_observation.Id);
        }

        [Fact]
        [Trait("Case", "OBS-005/C13")]
        public void Reopening_And_Moving_Onto_A_Closed_Observation_In_One_Update_Gives_The_Move_Message()
        {
            Scenario s = Arrange();
            zava_observation triaged = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            zava_observation closed = SeedObservation(s, zava_observation.zava_statusOptionSet.Closed);
            zava_correctiveaction action = SeedAction(s, triaged, zava_correctiveaction.zava_statusOptionSet.Done);

            InvalidPluginExecutionException ex = Refused(s.Pipeline, () => s.Pipeline.Service.Update(new zava_correctiveaction
            {
                Id = action.Id,
                zava_status = zava_correctiveaction.zava_statusOptionSet.Open,
                zava_observation = closed.ToEntityReference(),
            }));

            Assert.Equal("An Open corrective action cannot be moved to a Closed observation.", ex.Message);
            zava_correctiveaction saved = SavedAction(s.Pipeline, action.Id);
            Assert.Equal(triaged.Id, saved.zava_observation.Id);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, saved.zava_status);
        }

        [Fact]
        [Trait("Case", "OBS-005/C13")]
        public void A_Done_Action_Can_Be_Moved_Onto_A_Closed_Observation_And_An_Open_One_Onto_A_Triaged_One()
        {
            Scenario s = Arrange();
            zava_observation triaged = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            zava_observation otherTriaged = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            zava_observation closed = SeedObservation(s, zava_observation.zava_statusOptionSet.Closed);
            zava_correctiveaction done = SeedAction(s, triaged, zava_correctiveaction.zava_statusOptionSet.Done);
            zava_correctiveaction open = SeedAction(s, triaged);

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = done.Id, zava_observation = closed.ToEntityReference() });
            s.Pipeline.Service.Update(new zava_correctiveaction { Id = open.Id, zava_observation = otherTriaged.ToEntityReference() });

            Assert.Equal(closed.Id, SavedAction(s.Pipeline, done.Id).zava_observation.Id);
            Assert.Equal(otherTriaged.Id, SavedAction(s.Pipeline, open.Id).zava_observation.Id);
        }

        [Fact]
        [Trait("Case", "OBS-005/C14")]
        public void Completing_The_Last_Open_Action_Through_The_Api_Closes_The_Observation()
        {
            Scenario s = Arrange();
            zava_observation observation = SeedObservation(s, zava_observation.zava_statusOptionSet.Triaged);
            zava_correctiveaction action = SeedAction(s, observation);
            var request = new OrganizationRequest(CompleteCorrectiveActionPlugin.UniqueName);
            request[CompleteCorrectiveActionPlugin.CorrectiveActionIdParameter] = action.Id.ToString();
            request[CompleteCorrectiveActionPlugin.CompletionNoteParameter] = Note;

            OrganizationResponse response = s.Pipeline.Service.Execute(request);

            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, StatusOf(s.Pipeline, observation.Id));
            Assert.Equal(true, response.Results[CompleteCorrectiveActionPlugin.ObservationClosedProperty]);
        }

        [Fact]
        [Trait("Case", "OBS-006/C3")]
        public void A_Good_Practice_Goes_From_New_To_Closed_Without_Triage()
        {
            Scenario s = Arrange();
            zava_observation observation = ZavaData.Observation(s.Site);
            observation.zava_type = zava_observation.zava_typeOptionSet.Goodpractice;
            s.Pipeline.Seed(observation);

            s.Pipeline.Service.Update(new zava_observation { Id = observation.Id, zava_status = zava_observation.zava_statusOptionSet.Closed });

            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, StatusOf(s.Pipeline, observation.Id));
            Assert.Contains(s.Pipeline.ExecutionLog, e => e.EntityLogicalName == zava_observation.EntityLogicalNameValue && e.HandlerInvoked);
        }
    }
}
