namespace Zava.Safety.Plugins.Tests.zava_correctiveaction.Plugins
{
    using System;
    using System.Linq;
    using Microsoft.Xrm.Sdk;
    using Vela.Constants;
    using Vela.Testing;
    using Xunit;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Plugins.zava_correctiveaction.Plugins;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Acceptance tests of <see cref="CorrectiveActionRulesPlugin"/> (CA-001, CA-002) through <see cref="PluginPipeline"/>:
    /// the registration (Create and Update, PreOperation, filter, pre-image) runs as on Dataverse.
    /// </summary>
    public sealed class CorrectiveActionRulesPluginTests
    {
        private sealed class Scenario
        {
            public PluginPipeline Pipeline { get; set; }

            /// <summary>Severity 4, likelihood 3: High, 14 days.</summary>
            public zava_observation High { get; set; }

            /// <summary>Severity 1, likelihood 1: Low, 60 days.</summary>
            public zava_observation Low { get; set; }

            /// <summary>Severity 5, likelihood 5: Critical, 3 days.</summary>
            public zava_observation Critical { get; set; }

            /// <summary>No severity, likelihood 3.</summary>
            public zava_observation Unrated { get; set; }
        }

        private static Scenario Arrange()
        {
            zava_site site = ZavaData.Site(Guid.NewGuid());
            var s = new Scenario
            {
                High = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 4, 3),
                Low = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 1, 1),
                Critical = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 5, 5),
                Unrated = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.New, null, 3),
            };
            s.Pipeline = PluginPipeline.Empty()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(site, s.High, s.Low, s.Critical, s.Unrated);
            return s;
        }

        /// <summary>Seeds an action of <paramref name="observation"/> created 10 days ago, due created-on + 14.</summary>
        private static zava_correctiveaction SeedAction(Scenario s, zava_observation observation, out DateTime createdOn)
        {
            createdOn = ZavaData.TodayUtc.AddDays(-10).AddHours(9);
            var action = new zava_correctiveaction
            {
                Id = Guid.NewGuid(),
                zava_name = "Fix the oil leak",
                zava_observation = observation.ToEntityReference(),
                zava_risklevel = Zava_risklevel.High,
                zava_duedate = createdOn.Date.AddDays(14),
                zava_status = zava_correctiveaction.zava_statusOptionSet.Open,
                CreatedOn = createdOn,
            };
            s.Pipeline.Seed(action);
            return action;
        }

        private static zava_correctiveaction[] Actions(Scenario s) =>
            s.Pipeline.GetAll(zava_correctiveaction.EntityLogicalNameValue).Select(e => e.ToEntity<zava_correctiveaction>()).ToArray();

        private static zava_correctiveaction Saved(Scenario s, Guid id) => Actions(s).Single(a => a.Id == id);

        private static zava_correctiveaction NewAction(zava_observation observation, Zava_risklevel? risk, DateTime? due)
        {
            var action = new zava_correctiveaction { zava_name = "Fix the oil leak", zava_observation = observation.ToEntityReference() };
            if (risk.HasValue)
            {
                action.zava_risklevel = risk;
            }

            if (due.HasValue)
            {
                action.zava_duedate = due;
            }

            return action;
        }

        [Fact]
        [Trait("Case", "CA-001/C1")]
        public void Fires_On_Create_PreOperation()
        {
            Scenario s = Arrange();

            s.Pipeline.Service.Create(NewAction(s.High, Zava_risklevel.Low, ZavaData.TodayUtc));

            // CA-001/CA-002/CA-007 (rank 1) and OBS-005's Closed observation guard (rank 3, on the observation) both run
            // (amended 2026-12-24, zava-observation-closure).
            Assert.Equal(2, s.Pipeline.ExecutionLog.Count);
            Assert.All(s.Pipeline.ExecutionLog, run =>
            {
                Assert.Equal(typeof(CorrectiveActionRulesPlugin).FullName, run.PluginTypeName);
                Assert.Equal("Create", run.Message);
                Assert.Equal(PluginStages.PreOperation, run.Stage);
                Assert.True(run.HandlerInvoked);
            });
        }

        [Fact]
        [Trait("Case", "CA-001/C3")]
        public void Fires_On_Update_PreOperation()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = SeedAction(s, s.High, out _);

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_risklevel = Zava_risklevel.Low });

            var run = Assert.Single(s.Pipeline.ExecutionLog);
            Assert.Equal("Update", run.Message);
            Assert.Equal(PluginStages.PreOperation, run.Stage);
            Assert.True(run.HandlerInvoked);
        }

        [Fact]
        [Trait("Case", "CA-001/C1")]
        public void Create_Overwrites_The_Risk_Level_Sent()
        {
            Scenario s = Arrange();

            Guid id = s.Pipeline.Service.Create(NewAction(s.High, Zava_risklevel.Low, ZavaData.TodayUtc.AddDays(7)));

            Assert.Equal(Zava_risklevel.High, Saved(s, id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "CA-001/C2")]
        public void Create_Without_Risk_Level_Sets_It()
        {
            Scenario s = Arrange();

            Guid id = s.Pipeline.Service.Create(NewAction(s.High, null, ZavaData.TodayUtc.AddDays(7))); // a due date is required (CA-007)

            Assert.Equal(Zava_risklevel.High, Saved(s, id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "CA-001/C3")]
        public void Update_Overwrites_The_Risk_Level_Sent()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = SeedAction(s, s.High, out _);

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_risklevel = Zava_risklevel.Low });

            Assert.Equal(Zava_risklevel.High, Saved(s, action.Id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "CA-001/C3")]
        public void Update_Clearing_The_Risk_Level_Restores_It()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = SeedAction(s, s.High, out _);

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_risklevel = null });

            Assert.Equal(Zava_risklevel.High, Saved(s, action.Id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "CA-001/C4")]
        public void Moving_The_Action_To_Another_Observation_Recomputes_The_Risk_Level()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = SeedAction(s, s.High, out _);

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_observation = s.Low.ToEntityReference() });

            Assert.Equal(Zava_risklevel.Low, Saved(s, action.Id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "CA-001/C5")]
        public void An_Observation_Without_Severity_Leaves_The_Action_As_Sent()
        {
            Scenario s = Arrange();
            DateTime farAway = ZavaData.TodayUtc.AddDays(365);

            Guid id = s.Pipeline.Service.Create(NewAction(s.Unrated, Zava_risklevel.Medium, farAway));

            zava_correctiveaction saved = Saved(s, id);
            Assert.Equal(Zava_risklevel.Medium, saved.zava_risklevel);
            Assert.Equal(farAway, saved.zava_duedate.Value.Date);
            // With OBS-005's Closed observation guard, which also filters on the observation (amended 2026-12-24).
            Assert.Equal(2, s.Pipeline.ExecutionLog.Count);
            Assert.All(s.Pipeline.ExecutionLog, run => Assert.True(run.HandlerInvoked));
            Assert.Contains("no severity or likelihood", s.Pipeline.Trace.Output);
        }

        [Fact]
        [Trait("Case", "CA-001/C6")]
        public void An_Update_Of_An_Unfiltered_Column_Does_Not_Fire()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = SeedAction(s, s.High, out _);

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_name = "Renamed" });

            Assert.Empty(s.Pipeline.ExecutionLog);
            Assert.Equal("Renamed", Saved(s, action.Id).zava_name);
        }

        [Fact]
        [Trait("Case", "CA-001/C7")]
        public void An_Observation_Pair_Without_Matrix_Row_Is_Refused_And_Traced()
        {
            Scenario s = Arrange();
            zava_observation unmatched = ZavaData.Observation(null, zava_observation.zava_statusOptionSet.Triaged, ZavaData.MissingSeverity, ZavaData.MissingLikelihood);
            s.Pipeline.Seed(unmatched);

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Create(NewAction(unmatched, null, ZavaData.TodayUtc)));

            Assert.Contains("No risk matrix row exists for severity 2 and likelihood 2", ex.Message);
            Assert.Contains("ZAVA-REJECT No risk matrix row", s.Pipeline.Trace.Output);
            Assert.Empty(Actions(s));
        }

        [Fact]
        [Trait("Case", "CA-002/C1")]
        public void Create_Due_On_The_Last_Allowed_Day_Is_Saved()
        {
            Scenario s = Arrange();

            Guid id = s.Pipeline.Service.Create(NewAction(s.High, null, ZavaData.TodayUtc.AddDays(14)));

            Assert.Equal(ZavaData.TodayUtc.AddDays(14), Saved(s, id).zava_duedate.Value.Date);
        }

        [Fact]
        [Trait("Case", "CA-002/C2")]
        public void Create_Due_After_The_Window_Is_Refused_And_Traced()
        {
            Scenario s = Arrange();

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Create(NewAction(s.High, null, ZavaData.TodayUtc.AddDays(15))));

            Assert.Contains("is too late", ex.Message);
            Assert.Contains("within 14 days", ex.Message);
            Assert.Contains("ZAVA-REJECT", s.Pipeline.Trace.Output);
            Assert.Empty(Actions(s));
        }

        [Theory]
        [Trait("Case", "CA-002/C3")]
        [InlineData(0)]
        [InlineData(-5)]
        [InlineData(13)]
        public void Create_Due_Earlier_Is_Saved(int days)
        {
            Scenario s = Arrange();

            Guid id = s.Pipeline.Service.Create(NewAction(s.High, null, ZavaData.TodayUtc.AddDays(days)));

            Assert.Equal(ZavaData.TodayUtc.AddDays(days), Saved(s, id).zava_duedate.Value.Date);
        }

        [Fact]
        [Trait("Case", "CA-002/C4")]
        public void Update_Due_After_The_Created_On_Window_Is_Refused()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = SeedAction(s, s.High, out DateTime createdOn);
            DateTime tooLate = createdOn.Date.AddDays(15);   // today + 5: inside a window counted from today, not from created-on

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_duedate = tooLate }));

            Assert.Contains("is too late", ex.Message);
            Assert.Contains("ZAVA-REJECT", s.Pipeline.Trace.Output);
            Assert.Equal(createdOn.Date.AddDays(14), Saved(s, action.Id).zava_duedate.Value.Date);
        }

        [Fact]
        [Trait("Case", "CA-002/C5")]
        public void Update_Due_On_The_Last_Day_Of_The_Created_On_Window_Is_Saved()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = SeedAction(s, s.High, out DateTime createdOn);

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_duedate = createdOn.Date.AddDays(13) });
            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_duedate = createdOn.Date.AddDays(14) });

            Assert.Equal(createdOn.Date.AddDays(14), Saved(s, action.Id).zava_duedate.Value.Date);
        }

        // CA-002/C6 (clearing the due date was saved) is superseded by CA-007/C2 (2026-12-24).
        [Fact]
        [Trait("Case", "CA-007/C2")]
        public void Clearing_The_Due_Date_Is_Refused()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = SeedAction(s, s.High, out DateTime createdOn);

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_duedate = null }));

            Assert.Equal("A corrective action needs a due date. Set the due date before saving.", ex.Message);
            Assert.Contains("ZAVA-REJECT " + ex.Message, s.Pipeline.Trace.Output);
            Assert.Equal(createdOn.Date.AddDays(14), Saved(s, action.Id).zava_duedate.Value.Date);
        }

        [Fact]
        [Trait("Case", "CA-007/C3")]
        public void An_Update_That_Does_Not_Send_The_Due_Date_Keeps_It_Unchecked()
        {
            Scenario s = Arrange();
            // An action saved before CA-007, without due date: an update that does not send it is not refused.
            zava_correctiveaction action = ZavaData.CorrectiveAction(s.High, Guid.NewGuid(), dueInDays: null, riskLevel: Zava_risklevel.High);
            s.Pipeline.Seed(action);

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_risklevel = Zava_risklevel.Low });

            Assert.Equal(Zava_risklevel.High, Saved(s, action.Id).zava_risklevel);
        }

        [Fact]
        [Trait("Case", "CA-002/C7")]
        public void Moving_To_A_Shorter_Window_Checks_The_Stored_Due_Date()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = SeedAction(s, s.High, out _);

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_observation = s.Critical.ToEntityReference() }));

            Assert.Contains("within 3 days", ex.Message);
            zava_correctiveaction saved = Saved(s, action.Id);
            Assert.Equal(s.High.Id, saved.zava_observation.Id);
            Assert.Equal(Zava_risklevel.High, saved.zava_risklevel);
        }

        // CA-002/C8 (a create without due date was saved) is superseded by CA-007/C1 (2026-12-24).
        [Fact]
        [Trait("Case", "CA-007/C1")]
        public void Create_Without_Due_Date_Is_Refused()
        {
            Scenario s = Arrange();

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Create(NewAction(s.High, Zava_risklevel.Low, null)));

            Assert.Equal("A corrective action needs a due date. Set the due date before saving.", ex.Message);
            Assert.Contains("ZAVA-REJECT " + ex.Message, s.Pipeline.Trace.Output);
            Assert.Empty(Actions(s));
        }

        [Fact]
        [Trait("Case", "CA-007/C1")]
        public void Create_Without_Due_Date_Is_Refused_Even_Without_Observation()
        {
            Scenario s = Arrange();

            // A Web API or flow create may send only the name: the Create filter includes it, so CA-007 still runs.
            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Create(new zava_correctiveaction { zava_name = "Loose action" }));

            Assert.Equal("A corrective action needs a due date. Set the due date before saving.", ex.Message);
            Assert.Empty(Actions(s));
        }
    }
}
