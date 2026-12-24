namespace Zava.Safety.Plugins.Tests.zava_observation.Plugins
{
    using System;
    using System.Linq;
    using Microsoft.Xrm.Sdk;
    using Vela.Constants;
    using Vela.Testing;
    using Xunit;
    using Zava.Safety.Plugins.GlobalCustomApis;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Plugins.zava_correctiveaction.Plugins;
    using Zava.Safety.Plugins.zava_observation.Plugins;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Acceptance tests of OBS-003, the two risk-level steps of <see cref="AnonymousObservationPlugin"/>, through
    /// <see cref="PluginPipeline"/>: the registration (Create and Update, PreOperation, Sync, filter, pre-image) runs as
    /// on Dataverse. The class's other steps are registered too: OBS-002 (Create PostOperation, filter zava_anonymous)
    /// and OBS-004 (Update PreOperation, filter status and the triage fields, severity and likelihood included). OBS-004
    /// shares this class, stage and message, so an update sending the severity or the likelihood runs two steps: the
    /// tests that count runs say so, and tell OBS-003 by its trace ("risk level") or its result.
    /// </summary>
    public sealed class ObservationRiskLevelTests
    {
        private static readonly string PluginType = typeof(AnonymousObservationPlugin).FullName;

        private static PluginPipeline Arrange(params zava_observation[] observations) =>
            PluginPipeline.Empty()
                .Register<AnonymousObservationPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(observations);

        /// <summary>
        /// A New observation without site, with the pair and the stored risk level given. New, so OBS-004 (which checks
        /// only a Triaged one) lets every OBS-003 case through.
        /// </summary>
        private static zava_observation Seeded(int? severity, int? likelihood, Zava_risklevel? risk)
        {
            zava_observation observation = ZavaData.Observation(null, zava_observation.zava_statusOptionSet.New, severity, likelihood);
            observation.zava_risklevel = risk;
            return observation;
        }

        private static zava_observation[] Observations(PluginPipeline p) =>
            p.GetAll(zava_observation.EntityLogicalNameValue).Select(e => e.ToEntity<zava_observation>()).ToArray();

        private static zava_observation Saved(PluginPipeline p, Guid id) => Observations(p).Single(o => o.Id == id);

        private static PipelineExecutionEntry[] Runs(PluginPipeline p) =>
            p.ExecutionLog.Where(e => e.PluginTypeName == PluginType && e.Stage == PluginStages.PreOperation).ToArray();

        private static void AssertRejectTraced(PluginPipeline p, InvalidPluginExecutionException ex) =>
            Assert.Contains("ZAVA-REJECT " + ex.Message, p.Trace.Output);

        [Fact]
        [Trait("Case", "OBS-003/C1")]
        public void A_Forced_Low_On_A_Critical_Observation_Stays_Critical()
        {
            zava_observation critical = Seeded(5, 5, Zava_risklevel.Critical);
            PluginPipeline p = Arrange(critical);

            p.Service.Update(new zava_observation { Id = critical.Id, zava_risklevel = Zava_risklevel.Low });

            PipelineExecutionEntry run = Assert.Single(p.ExecutionLog);
            Assert.Equal(PluginType, run.PluginTypeName);
            Assert.Equal("Update", run.Message);
            Assert.Equal(PluginStages.PreOperation, run.Stage);
            Assert.True(run.HandlerInvoked);
            zava_observation saved = Saved(p, critical.Id);
            Assert.Equal(Zava_risklevel.Critical, saved.zava_risklevel);
            Assert.Equal(5, saved.zava_severity);
            Assert.Equal(5, saved.zava_likelihood);
            Assert.Contains("set to Critical", p.Trace.Output);
        }

        [Fact]
        [Trait("Case", "OBS-003/C2")]
        public void Clearing_The_Risk_Level_Restores_It()
        {
            zava_observation high = Seeded(4, 3, Zava_risklevel.High);
            PluginPipeline p = Arrange(high);

            p.Service.Update(new zava_observation { Id = high.Id, zava_risklevel = null });

            Assert.Equal(Zava_risklevel.High, Saved(p, high.Id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "OBS-003/C3")]
        public void Updating_Only_The_Severity_Recomputes_With_The_Stored_Likelihood()
        {
            zava_observation low = Seeded(1, 1, Zava_risklevel.Low);
            PluginPipeline p = Arrange(low);

            p.Service.Update(new zava_observation { Id = low.Id, zava_severity = 5 });

            zava_observation saved = Saved(p, low.Id);
            Assert.Equal(5, saved.zava_severity);
            Assert.Equal(1, saved.zava_likelihood);
            Assert.Equal(Zava_risklevel.Medium, saved.zava_risklevel);
        }

        [Fact]
        [Trait("Case", "OBS-003/C3")]
        public void Updating_Only_The_Likelihood_Recomputes_With_The_Stored_Severity()
        {
            zava_observation low = Seeded(4, 1, Zava_risklevel.Low);
            PluginPipeline p = Arrange(low);

            p.Service.Update(new zava_observation { Id = low.Id, zava_likelihood = 5 });

            Assert.Equal(Zava_risklevel.Critical, Saved(p, low.Id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "OBS-003/C4")]
        public void Create_Overwrites_The_Risk_Level_Sent()
        {
            PluginPipeline p = Arrange();

            Guid id = p.Service.Create(new zava_observation
            {
                zava_name = "Crane load over the walkway",
                zava_severity = 5,
                zava_likelihood = 5,
                zava_risklevel = Zava_risklevel.Low,
            });

            PipelineExecutionEntry run = Assert.Single(p.ExecutionLog);
            Assert.Equal("Create", run.Message);
            Assert.Equal(PluginStages.PreOperation, run.Stage);
            Assert.True(run.HandlerInvoked);
            Assert.Equal(Zava_risklevel.Critical, Saved(p, id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "OBS-003/C4")]
        public void Create_Without_Risk_Level_Sets_It()
        {
            PluginPipeline p = Arrange();

            Guid id = p.Service.Create(new zava_observation { zava_name = "Oil leak", zava_severity = 4, zava_likelihood = 3 });

            Assert.Equal(Zava_risklevel.High, Saved(p, id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "OBS-003/C5")]
        public void An_Observation_Without_Likelihood_Keeps_The_Risk_Level_Sent()
        {
            zava_observation unrated = Seeded(4, null, null);
            PluginPipeline p = Arrange(unrated);

            p.Service.Update(new zava_observation { Id = unrated.Id, zava_risklevel = Zava_risklevel.Low });

            Assert.True(Assert.Single(p.ExecutionLog).HandlerInvoked);
            Assert.Equal(Zava_risklevel.Low, Saved(p, unrated.Id).zava_risklevel);
            Assert.Contains("no severity or likelihood", p.Trace.Output);
        }

        [Fact]
        [Trait("Case", "OBS-003/C6")]
        public void Clearing_The_Severity_Leaves_The_Risk_Level_As_Sent()
        {
            zava_observation high = Seeded(4, 3, Zava_risklevel.High);
            PluginPipeline p = Arrange(high);

            p.Service.Update(new zava_observation { Id = high.Id, zava_severity = null, zava_risklevel = Zava_risklevel.Low });

            // OBS-003 and OBS-004 (not Triaged: nothing to check) both run.
            Assert.Equal(2, p.ExecutionLog.Count(r => r.HandlerInvoked));
            zava_observation saved = Saved(p, high.Id);
            Assert.Null(saved.zava_severity);
            Assert.Equal(Zava_risklevel.Low, saved.zava_risklevel);
            Assert.Contains("no severity or likelihood", p.Trace.Output);
        }

        [Fact]
        [Trait("Case", "OBS-003/C6")]
        public void Clearing_The_Likelihood_Leaves_The_Risk_Level_As_Sent()
        {
            zava_observation high = Seeded(4, 3, Zava_risklevel.High);
            PluginPipeline p = Arrange(high);

            p.Service.Update(new zava_observation { Id = high.Id, zava_likelihood = null, zava_risklevel = Zava_risklevel.Low });

            // OBS-003 and OBS-004 (not Triaged: nothing to check) both run.
            Assert.Equal(2, p.ExecutionLog.Count(r => r.HandlerInvoked));
            zava_observation saved = Saved(p, high.Id);
            Assert.Null(saved.zava_likelihood);
            Assert.Equal(Zava_risklevel.Low, saved.zava_risklevel);
            Assert.Contains("no severity or likelihood", p.Trace.Output);
        }

        [Fact]
        [Trait("Case", "OBS-003/C7")]
        public void Create_With_Severity_Only_Keeps_The_Risk_Level_Sent()
        {
            PluginPipeline p = Arrange();

            Guid id = p.Service.Create(new zava_observation { zava_name = "Ladder", zava_severity = 5, zava_risklevel = Zava_risklevel.Medium });

            Assert.True(Assert.Single(p.ExecutionLog).HandlerInvoked);
            Assert.Equal(Zava_risklevel.Medium, Saved(p, id).zava_risklevel);
            Assert.Contains("no severity or likelihood", p.Trace.Output);
        }

        [Fact]
        [Trait("Case", "OBS-003/C8")]
        public void An_Update_Of_An_Unfiltered_Column_Does_Not_Fire()
        {
            zava_observation high = Seeded(4, 3, Zava_risklevel.Low);
            PluginPipeline p = Arrange(high);

            p.Service.Update(new zava_observation
            {
                Id = high.Id,
                zava_name = "Renamed",
                zava_status = zava_observation.zava_statusOptionSet.Closed,
            });

            // Only the status steps run: OBS-004 (Closed is not checked) and OBS-005's Closed guard (no open action):
            // OBS-003 traces nothing (amended 2026-12-24, zava-observation-closure).
            Assert.Equal(2, p.ExecutionLog.Count);
            Assert.All(p.ExecutionLog, run => Assert.True(run.HandlerInvoked));
            Assert.DoesNotContain("risk level", p.Trace.Output);
            zava_observation saved = Saved(p, high.Id);
            Assert.Equal("Renamed", saved.zava_name);
            Assert.Equal(Zava_risklevel.Low, saved.zava_risklevel);
        }

        [Theory]
        [Trait("Case", "OBS-003/C9")]
        [InlineData(6, null, "Severity must be between 1 and 5")]
        [InlineData(0, null, "Severity must be between 1 and 5")]
        [InlineData(null, 0, "Likelihood must be between 1 and 5")]
        [InlineData(null, 6, "Likelihood must be between 1 and 5")]
        public void An_Out_Of_Range_Value_Is_Refused_And_Traced(int? severity, int? likelihood, string message)
        {
            zava_observation high = Seeded(4, 3, Zava_risklevel.High);
            PluginPipeline p = Arrange(high);
            var update = new zava_observation { Id = high.Id };
            if (severity.HasValue)
            {
                update.zava_severity = severity;
            }

            if (likelihood.HasValue)
            {
                update.zava_likelihood = likelihood;
            }

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => p.Service.Update(update));

            Assert.Contains(message, ex.Message);
            AssertRejectTraced(p, ex);
            zava_observation saved = Saved(p, high.Id);
            Assert.Equal(4, saved.zava_severity);
            Assert.Equal(3, saved.zava_likelihood);
            Assert.Equal(Zava_risklevel.High, saved.zava_risklevel);
        }

        [Fact]
        [Trait("Case", "OBS-003/C10")]
        public void A_Pair_Without_Matrix_Row_Is_Refused_And_Traced()
        {
            PluginPipeline p = Arrange();

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => p.Service.Create(new zava_observation
            {
                zava_name = "Unmatched",
                zava_severity = ZavaData.MissingSeverity,
                zava_likelihood = ZavaData.MissingLikelihood,
            }));

            Assert.Contains("No risk matrix row exists for severity 2 and likelihood 2", ex.Message);
            AssertRejectTraced(p, ex);
            Assert.Empty(Observations(p));
        }

        [Fact]
        [Trait("Case", "OBS-003/C11")]
        public void Confirm_Triage_Update_Fires_The_Step_Once_And_Agrees()
        {
            zava_site site = ZavaData.Site(Guid.NewGuid());
            zava_observation observation = ZavaData.Observation(site);
            zava_area area = ZavaData.Area(site);
            observation.zava_area = area.ToEntityReference(); // a triage needs an area (OBS-001/C14)
            observation.zava_equipment = zava_observation.zava_equipmentOptionSet.Press; // and an equipment (OBS-001/C19)
            PluginPipeline p = Arrange()
                .Register<ConfirmTriagePlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(site, area, observation)
                .Seed(ZavaData.OwnerTeam(site.zava_name + " team")); // the triage shares the action with it (OBS-001)
            var request = new OrganizationRequest(ConfirmTriagePlugin.UniqueName);
            request[ConfirmTriagePlugin.ObservationIdParameter] = observation.Id.ToString();
            request[ConfirmTriagePlugin.SeverityParameter] = 4;
            request[ConfirmTriagePlugin.LikelihoodParameter] = 3;
            request[ConfirmTriagePlugin.ActionTitleParameter] = "Fix the oil leak";

            OrganizationResponse response = p.Service.Execute(request);

            // The update runs OBS-003, OBS-004 (the observation is complete, so OBS-004 lets it through) and OBS-005's
            // Closed guard (not Closed: nothing counted); OBS-003 traces once (amended 2026-12-24).
            PipelineExecutionEntry[] runs = Runs(p);
            Assert.Equal(3, runs.Length);
            Assert.All(runs, run =>
            {
                Assert.Equal("Update", run.Message);
                Assert.Equal(2, run.Depth);
                Assert.True(run.HandlerInvoked);
            });
            Assert.Single(p.Trace.Output.Split('\n'), line => line.Contains("risk level sent"));
            Assert.Equal("High", response[ConfirmTriagePlugin.RiskLevelProperty]);
            zava_observation saved = Saved(p, observation.Id);
            Assert.Equal(Zava_risklevel.High, saved.zava_risklevel);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, saved.zava_status);
            zava_correctiveaction action = Assert.Single(
                p.GetAll(zava_correctiveaction.EntityLogicalNameValue).Select(e => e.ToEntity<zava_correctiveaction>()));
            Assert.Equal(Zava_risklevel.High, action.zava_risklevel);
        }

        [Fact]
        [Trait("Case", "OBS-003/C11")]
        public void Confirm_Triage_As_Duplicate_Does_Not_Fire_The_Step()
        {
            zava_site site = ZavaData.Site(Guid.NewGuid());
            zava_observation observation = ZavaData.Observation(site);
            zava_observation original = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 4, 3);
            PluginPipeline p = Arrange()
                .Register<ConfirmTriagePlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(site, observation, original);
            var request = new OrganizationRequest(ConfirmTriagePlugin.UniqueName);
            request[ConfirmTriagePlugin.ObservationIdParameter] = observation.Id.ToString();
            request[ConfirmTriagePlugin.SeverityParameter] = 9;
            request[ConfirmTriagePlugin.LikelihoodParameter] = 9;
            request[ConfirmTriagePlugin.ActionTitleParameter] = "n/a";
            request[ConfirmTriagePlugin.DuplicateOfIdParameter] = original.Id.ToString();

            p.Service.Execute(request);

            // Only the status steps run: OBS-004 (Duplicate is not checked) and OBS-005's Closed guard (not Closed):
            // OBS-003 traces nothing (amended 2026-12-24).
            Assert.Equal(2, Runs(p).Length);
            Assert.All(Runs(p), run => Assert.True(run.HandlerInvoked));
            Assert.DoesNotContain("risk level", p.Trace.Output);
            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, Saved(p, observation.Id).zava_status);
        }

        [Fact]
        [Trait("Case", "OBS-003/C12")]
        public void The_Anonymous_Owner_Update_Does_Not_Fire_The_Step()
        {
            zava_site lyon = ZavaData.NamedSite(ZavaData.Lyon);
            Team lyonTeam = ZavaData.OwnerTeam(ZavaData.Lyon + " team");
            PluginPipeline p = Arrange()
                .Seed(lyon, lyonTeam);

            Guid id = p.Service.Create(new zava_observation
            {
                zava_name = "Forklift near the dock office",
                zava_site = lyon.ToEntityReference(),
                zava_anonymous = true,
                zava_severity = 4,
                zava_likelihood = 3,
            });

            PipelineExecutionEntry run = Assert.Single(Runs(p));
            Assert.Equal("Create", run.Message);
            Assert.True(run.HandlerInvoked);
            zava_observation saved = Saved(p, id);
            Assert.Equal(lyonTeam.Id, saved.OwnerId.Id);
            Assert.Equal(Zava_risklevel.High, saved.zava_risklevel);
        }

        private static PluginPipeline ArrangeFieldWorker() => ArrangeFieldWorker(out _);

        private static PluginPipeline ArrangeFieldWorker(out Guid reporterId)
        {
            Guid reporter = Guid.NewGuid();
            reporterId = reporter;
            Guid businessUnit = Guid.NewGuid();
            return Arrange()
                .WithCurrentUser(reporter)
                .WithSecurity(sec => sec
                    .BusinessUnit(businessUnit)
                    .Role(Roles.ZavaFieldWorkerName, Roles.ZavaFieldWorkerId, Roles.ZavaFieldWorker)
                    .User(reporter, businessUnit, Roles.ZavaFieldWorkerName));
        }

        [Fact]
        [Trait("Case", "OBS-003/C13")]
        public void A_Field_Worker_Report_Without_Pair_Is_Saved_Without_Reading_The_Matrix()
        {
            PluginPipeline p = ArrangeFieldWorker();

            Guid id = p.Service.Create(new zava_observation
            {
                zava_name = "Blocked fire exit",
                zava_severity = null,
                zava_likelihood = null,
            });

            Assert.True(Assert.Single(p.ExecutionLog).HandlerInvoked);
            Assert.Contains("no severity or likelihood", p.Trace.Output);
            Assert.Null(Saved(p, id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "OBS-003/C14")]
        public void A_Field_Worker_Report_With_A_Pair_Gets_The_Matrix_Level()
        {
            PluginPipeline p = ArrangeFieldWorker(out Guid reporter);

            Guid id = p.Service.Create(new zava_observation
            {
                zava_name = "Blocked fire exit",
                zava_severity = 4,
                zava_likelihood = 3,
                zava_risklevel = Zava_risklevel.Low,
            });

            Assert.True(Assert.Single(p.ExecutionLog).HandlerInvoked);
            zava_observation saved = Saved(p, id);
            Assert.Equal(Zava_risklevel.High, saved.zava_risklevel);
            Assert.Contains("set to High", p.Trace.Output);

            // Only the read is elevated: the record is written by the reporter, as sent.
            Assert.Equal(reporter, saved.OwnerId.Id);
            Assert.Equal(reporter, saved.CreatedBy.Id);
        }
    }
}
