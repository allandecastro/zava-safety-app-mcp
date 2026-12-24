namespace Zava.Safety.Plugins.Tests.zava_correctiveaction.Plugins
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
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Acceptance tests of CA-006, the Done guard steps of <see cref="CorrectiveActionRulesPlugin"/> (Create filtered on
    /// the status, Update with a pre-image; PreOperation, Sync), and its interplay with zava_CompleteCorrectiveAction.
    /// </summary>
    public sealed class CorrectiveActionDoneGuardTests
    {
        private const string NoteRequired = "A corrective action can be set to Done only with a completion note. Write what was done in the completion note.";

        private static readonly Guid Me = Guid.NewGuid();

        private sealed class Scenario
        {
            public PluginPipeline Pipeline { get; set; }

            public zava_observation Observation { get; set; }
        }

        private static Scenario Arrange()
        {
            zava_site site = ZavaData.Site(Guid.NewGuid());
            zava_observation observation = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 4, 3);
            PluginPipeline pipeline = PluginPipeline.Empty()
                .WithCurrentUser(Me)
                .WithService<ICorrectiveActionAccessService>(new CorrectiveActionAccessFake())
                .Register<CompleteCorrectiveActionPlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(site, observation);
            return new Scenario { Pipeline = pipeline, Observation = observation };
        }

        private static zava_correctiveaction Seed(Scenario s, zava_correctiveaction.zava_statusOptionSet status, string note = null, DateTime? completedOn = null)
        {
            zava_correctiveaction action = ZavaData.CorrectiveAction(s.Observation, Me, 5, status: status, riskLevel: Zava_risklevel.High);
            action.zava_completionnote = note;
            action.zava_completedon = completedOn;
            s.Pipeline.Seed(action);
            return action;
        }

        private static zava_correctiveaction[] Actions(Scenario s) =>
            s.Pipeline.GetAll(zava_correctiveaction.EntityLogicalNameValue).Select(e => e.ToEntity<zava_correctiveaction>()).ToArray();

        private static zava_correctiveaction Saved(Scenario s, Guid id) => Actions(s).Single(a => a.Id == id);

        private static InvalidPluginExecutionException Refused(Scenario s, Action save)
        {
            var ex = Assert.Throws<InvalidPluginExecutionException>(() => save());
            Assert.Equal(NoteRequired, ex.Message);
            Assert.Contains("ZAVA-REJECT " + ex.Message, s.Pipeline.Trace.Output);
            return ex;
        }

        [Theory]
        [Trait("Case", "CA-006/C1")]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Done_Without_A_Completion_Note_Is_Refused(string note)
        {
            Scenario s = Arrange();
            zava_correctiveaction action = Seed(s, zava_correctiveaction.zava_statusOptionSet.Open);
            var update = new zava_correctiveaction { Id = action.Id, zava_status = zava_correctiveaction.zava_statusOptionSet.Done };
            if (note != null)
            {
                update.zava_completionnote = note;
            }

            Refused(s, () => s.Pipeline.Service.Update(update));

            zava_correctiveaction saved = Saved(s, action.Id);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Open, saved.zava_status);
            Assert.Null(saved.zava_completedon);
        }

        [Fact]
        [Trait("Case", "CA-006/C2")]
        public void Done_With_A_Note_Stamps_Completed_On_When_Empty()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = Seed(s, zava_correctiveaction.zava_statusOptionSet.Open);
            DateTime before = DateTime.UtcNow;

            s.Pipeline.Service.Update(new zava_correctiveaction
            {
                Id = action.Id,
                zava_status = zava_correctiveaction.zava_statusOptionSet.Done,
                zava_completionnote = "Replaced the seal.",
            });

            DateTime after = DateTime.UtcNow;
            zava_correctiveaction saved = Saved(s, action.Id);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, saved.zava_status);
            Assert.InRange(saved.zava_completedon.Value, before, after);

            // PreOperation: CA-006 (rank 2) and OBS-005's reopen guard (rank 3, filters on the status); OBS-005's closing
            // step runs PostOperation (amended 2026-12-24, zava-observation-closure).
            PipelineExecutionEntry[] pre = s.Pipeline.ExecutionLog.Where(e => e.Stage == PluginStages.PreOperation).ToArray();
            Assert.Equal(2, pre.Length);
            Assert.All(pre, run => Assert.Equal("Update", run.Message));
        }

        [Fact]
        [Trait("Case", "CA-006/C2")]
        public void The_Stored_Note_Counts_When_Only_The_Status_Is_Sent()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = Seed(s, zava_correctiveaction.zava_statusOptionSet.Open, note: "Seal ordered and fitted.");

            s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_status = zava_correctiveaction.zava_statusOptionSet.Done });

            zava_correctiveaction saved = Saved(s, action.Id);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, saved.zava_status);
            Assert.NotNull(saved.zava_completedon);
        }

        [Fact]
        [Trait("Case", "CA-006/C3")]
        public void A_Completed_On_Sent_Or_Stored_Is_Kept()
        {
            Scenario s = Arrange();
            DateTime sent = new DateTime(2026, 12, 20, 16, 45, 0, DateTimeKind.Utc);
            DateTime stored = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
            zava_correctiveaction first = Seed(s, zava_correctiveaction.zava_statusOptionSet.Open);
            zava_correctiveaction second = Seed(s, zava_correctiveaction.zava_statusOptionSet.Done, note: "Done earlier.", completedOn: stored);

            s.Pipeline.Service.Update(new zava_correctiveaction
            {
                Id = first.Id,
                zava_status = zava_correctiveaction.zava_statusOptionSet.Done,
                zava_completionnote = "Replaced the seal.",
                zava_completedon = sent,
            });
            s.Pipeline.Service.Update(new zava_correctiveaction { Id = second.Id, zava_completionnote = "Done earlier, seal replaced." });

            Assert.Equal(sent, Saved(s, first.Id).zava_completedon);
            Assert.Equal(stored, Saved(s, second.Id).zava_completedon);
        }

        [Fact]
        [Trait("Case", "CA-006/C4")]
        public void Create_As_Done_Needs_A_Note_And_Gets_Completed_On()
        {
            Scenario s = Arrange();
            zava_correctiveaction withoutNote = NewDone(s, null);
            zava_correctiveaction withNote = NewDone(s, "Fixed on the spot.");

            Refused(s, () => s.Pipeline.Service.Create(withoutNote));
            Guid id = s.Pipeline.Service.Create(withNote);

            zava_correctiveaction saved = Assert.Single(Actions(s));
            Assert.Equal(id, saved.Id);
            Assert.NotNull(saved.zava_completedon);
        }

        private static zava_correctiveaction NewDone(Scenario s, string note) => new zava_correctiveaction
        {
            zava_name = "Fix the oil leak",
            zava_observation = s.Observation.ToEntityReference(),
            zava_duedate = ZavaData.TodayUtc.AddDays(5),
            zava_status = zava_correctiveaction.zava_statusOptionSet.Done,
            zava_completionnote = note,
        };

        [Theory]
        [Trait("Case", "CA-006/C5")]
        [InlineData(null)]
        [InlineData("  ")]
        public void Clearing_The_Note_Of_A_Done_Action_Is_Refused(string note)
        {
            Scenario s = Arrange();
            zava_correctiveaction action = Seed(s, zava_correctiveaction.zava_statusOptionSet.Done, note: "Replaced the seal.", completedOn: DateTime.UtcNow.AddDays(-1));

            Refused(s, () => s.Pipeline.Service.Update(new zava_correctiveaction { Id = action.Id, zava_completionnote = note }));

            Assert.Equal("Replaced the seal.", Saved(s, action.Id).zava_completionnote);
        }

        [Fact]
        [Trait("Case", "CA-006/C6")]
        public void An_Open_Action_Needs_No_Note_And_Gets_No_Date()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = Seed(s, zava_correctiveaction.zava_statusOptionSet.Done, note: "Too early.", completedOn: DateTime.UtcNow.AddDays(-1));

            s.Pipeline.Service.Update(new zava_correctiveaction
            {
                Id = action.Id,
                zava_status = zava_correctiveaction.zava_statusOptionSet.Open,
                zava_completionnote = null,
                zava_completedon = null,
            });

            zava_correctiveaction saved = Saved(s, action.Id);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Open, saved.zava_status);
            Assert.Null(saved.zava_completedon);
            Assert.Contains("is not Done", s.Pipeline.Trace.Output);
        }

        [Fact]
        [Trait("Case", "CA-006/C7")]
        public void Complete_Corrective_Action_Passes_And_Its_Date_Is_Kept()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = Seed(s, zava_correctiveaction.zava_statusOptionSet.Open);
            var request = new OrganizationRequest(CompleteCorrectiveActionPlugin.UniqueName);
            request[CompleteCorrectiveActionPlugin.CorrectiveActionIdParameter] = action.Id.ToString();
            request[CompleteCorrectiveActionPlugin.CompletionNoteParameter] = "Replaced the seal.";

            OrganizationResponse response = s.Pipeline.Service.Execute(request);

            zava_correctiveaction saved = Saved(s, action.Id);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, saved.zava_status);
            Assert.Equal((DateTime)response.Results[CompleteCorrectiveActionPlugin.CompletedOnProperty], saved.zava_completedon.Value);
            Assert.Contains(s.Pipeline.ExecutionLog, e => e.PluginTypeName == typeof(CorrectiveActionRulesPlugin).FullName && e.HandlerInvoked);
            Assert.Contains("completed on kept", s.Pipeline.Trace.Output);
        }
    }
}
