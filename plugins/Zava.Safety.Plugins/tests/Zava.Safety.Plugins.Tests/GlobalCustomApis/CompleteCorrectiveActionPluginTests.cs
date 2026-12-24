namespace Zava.Safety.Plugins.Tests.GlobalCustomApis
{
    using System;
    using System.Linq;
    using Microsoft.Crm.Sdk.Messages;
    using Microsoft.Xrm.Sdk;
    using Vela.CustomApi;
    using Vela.Testing;
    using Vela.Testing.Security;
    using Xunit;
    using Zava.Safety.Plugins.GlobalCustomApis;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Plugins.zava_correctiveaction.Plugins;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Acceptance tests of zava_CompleteCorrectiveAction (CA-005). The pipeline registers
    /// <see cref="CorrectiveActionRulesPlugin"/> too, so the completion update meets CA-001, CA-002 and CA-006 as on
    /// Dataverse.
    /// </summary>
    public sealed class CompleteCorrectiveActionPluginTests
    {
        private static readonly Guid Me = Guid.NewGuid();

        private sealed class Scenario
        {
            public PluginPipeline Pipeline { get; set; }

            public zava_observation Observation { get; set; }

            public zava_correctiveaction Action { get; set; }
        }

        // An Open action of an S4 L3 (High, 14 days) observation, owned by the caller, due in 5 days.
        private static Scenario Arrange(
            zava_correctiveaction.zava_statusOptionSet? status = zava_correctiveaction.zava_statusOptionSet.Open,
            Zava_risklevel riskLevel = Zava_risklevel.High,
            int dueInDays = 5)
        {
            zava_site site = ZavaData.Site(Guid.NewGuid());
            zava_observation observation = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 4, 3);
            zava_correctiveaction action = ZavaData.CorrectiveAction(observation, Me, dueInDays, status: status, riskLevel: riskLevel);
            PluginPipeline pipeline = PluginPipeline.Empty()
                .WithCurrentUser(Me)
                .WithService<ICorrectiveActionAccessService>(new CorrectiveActionAccessFake())
                .Register<CompleteCorrectiveActionPlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(site)
                .Seed(observation)
                .Seed(action);
            return new Scenario { Pipeline = pipeline, Observation = observation, Action = action };
        }

        private static OrganizationRequest Request(string correctiveActionId, string completionNote = "Replaced the seal.")
        {
            var request = new OrganizationRequest(CompleteCorrectiveActionPlugin.UniqueName);
            request[CompleteCorrectiveActionPlugin.CorrectiveActionIdParameter] = correctiveActionId;
            request[CompleteCorrectiveActionPlugin.CompletionNoteParameter] = completionNote;
            return request;
        }

        private static zava_correctiveaction Saved(Scenario s) =>
            s.Pipeline.GetAll(zava_correctiveaction.EntityLogicalNameValue).Single(e => e.Id == s.Action.Id).ToEntity<zava_correctiveaction>();

        private static InvalidPluginExecutionException Refused(Scenario s, OrganizationRequest request) =>
            Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(request));

        // Every refusal is traced "ZAVA-REJECT <reason>" before the exception.
        private static void AssertRejectTraced(Scenario s, InvalidPluginExecutionException ex) =>
            Assert.Contains("ZAVA-REJECT " + ex.Message, s.Pipeline.Trace.Output);

        private static void AssertUntouched(Scenario s)
        {
            zava_correctiveaction saved = Saved(s);
            Assert.Equal(s.Action.zava_status, saved.zava_status);
            Assert.Null(saved.zava_completionnote);
            Assert.Null(saved.zava_completedon);
        }

        [Fact]
        [Trait("Case", "CA-005/C1")]
        public void Completes_An_Open_Action_With_The_Trimmed_Note_And_Returns_Done()
        {
            Scenario s = Arrange();
            DateTime before = DateTime.UtcNow;

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(s.Action.Id.ToString(), "  Replaced the seal.  "));

            DateTime after = DateTime.UtcNow;
            zava_correctiveaction saved = Saved(s);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, saved.zava_status);
            Assert.Equal("Replaced the seal.", saved.zava_completionnote);
            Assert.InRange(saved.zava_completedon.Value, before, after);
            Assert.Equal("Done", response.Results[CompleteCorrectiveActionPlugin.StatusProperty]);
            Assert.Equal(saved.zava_completedon.Value, (DateTime)response.Results[CompleteCorrectiveActionPlugin.CompletedOnProperty]);
        }

        [Theory]
        [Trait("Case", "CA-005/C2")]
        [InlineData("not-a-guid")]
        [InlineData("")]
        [InlineData("12345")]
        public void Rejects_An_Id_That_Is_Not_A_Guid_And_Writes_Nothing(string id)
        {
            Scenario s = Arrange();

            InvalidPluginExecutionException ex = Refused(s, Request(id));

            Assert.Contains("CorrectiveActionId", ex.Message);
            Assert.Contains("is not a valid GUID", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "CA-005/C3")]
        public void Rejects_An_Unknown_Id()
        {
            Scenario s = Arrange();
            Guid unknown = Guid.NewGuid();

            InvalidPluginExecutionException ex = Refused(s, Request(unknown.ToString()));

            Assert.Contains($"Corrective action {unknown} does not exist or you cannot read it", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        // CA-005/C4: read as the caller. A role that reads and writes only its own actions does not see another user's.
        [Fact]
        [Trait("Case", "CA-005/C4")]
        public void Rejects_An_Action_The_Caller_Cannot_Read_As_Not_Found()
        {
            Guid other = Guid.NewGuid();
            Guid bu = Guid.NewGuid();
            const string ownActionsOnly = "Own corrective actions only";
            zava_site site = ZavaData.Site(Guid.NewGuid());
            zava_observation observation = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 4, 3);
            zava_correctiveaction othersAction = ZavaData.CorrectiveAction(observation, other, 5);
            PluginPipeline pipeline = PluginPipeline.Empty()
                .WithCurrentUser(Me)
                .WithService<ICorrectiveActionAccessService>(new CorrectiveActionAccessFake())
                .WithSecurity(sec => sec
                    .BusinessUnit(bu, Guid.Empty)
                    .Role(ownActionsOnly, r => r.Grant("zava_correctiveaction", AccessLevel.User, Privilege.Read, Privilege.Write))
                    .User(Me, bu, ownActionsOnly)
                    .User(other, bu, ownActionsOnly))
                .Register<CompleteCorrectiveActionPlugin>()
                .Seed(site)
                .Seed(observation)
                .Seed(othersAction);
            var s = new Scenario { Pipeline = pipeline, Observation = observation, Action = othersAction };

            InvalidPluginExecutionException ex = Refused(s, Request(othersAction.Id.ToString()));

            Assert.Contains("does not exist or you cannot read it", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "CA-005/C5")]
        public void Rejects_An_Action_That_Is_Done()
        {
            Scenario s = Arrange(status: zava_correctiveaction.zava_statusOptionSet.Done);

            InvalidPluginExecutionException ex = Refused(s, Request(s.Action.Id.ToString()));

            Assert.Contains("is Done", ex.Message);
            Assert.Contains("Only an Open corrective action can be completed.", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "CA-005/C5")]
        public void Rejects_An_Action_Without_Status()
        {
            Scenario s = Arrange(status: null);

            InvalidPluginExecutionException ex = Refused(s, Request(s.Action.Id.ToString()));

            Assert.Contains("has no status", ex.Message);
            Assert.Contains("Only an Open corrective action can be completed.", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "CA-005/C5")]
        public void A_Repeated_Call_Is_Rejected_And_Keeps_The_First_Completion()
        {
            Scenario s = Arrange();
            s.Pipeline.Service.Execute(Request(s.Action.Id.ToString(), "First note."));
            DateTime? firstCompletedOn = Saved(s).zava_completedon;

            InvalidPluginExecutionException ex = Refused(s, Request(s.Action.Id.ToString(), "Second note."));

            Assert.Contains("is Done", ex.Message);
            AssertRejectTraced(s, ex);
            Assert.Equal("First note.", Saved(s).zava_completionnote);
            Assert.Equal(firstCompletedOn, Saved(s).zava_completedon);
        }

        [Theory]
        [Trait("Case", "CA-005/C6")]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\r\n\t")]
        public void Rejects_An_Empty_Or_Blank_Note(string note)
        {
            Scenario s = Arrange();

            InvalidPluginExecutionException ex = Refused(s, Request(s.Action.Id.ToString(), note));

            Assert.Equal("A completion note is required.", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "CA-005/C7")]
        public void Rejects_A_Note_Longer_Than_2000_Characters()
        {
            Scenario s = Arrange();

            InvalidPluginExecutionException ex = Refused(s, Request(s.Action.Id.ToString(), " " + new string('a', 2001) + " "));

            Assert.Contains("2000", ex.Message);
            Assert.Contains("2001", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "CA-005/C7")]
        public void Accepts_A_Note_Of_2000_Characters_Once_Trimmed()
        {
            Scenario s = Arrange();
            string note = new string('a', 2000);

            s.Pipeline.Service.Execute(Request(s.Action.Id.ToString(), "  " + note + "  "));

            Assert.Equal(note, Saved(s).zava_completionnote);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, Saved(s).zava_status);
        }

        // CA-005/C8: the stored risk level (Low) differs from the observation's matrix level (S4 L3 = High) and the due
        // date (today + 40) is beyond its 14-day window. CA-001/CA-002 would change or refuse it if they ran.
        [Fact]
        [Trait("Case", "CA-005/C8")]
        public void Completion_Is_Neither_Refused_Nor_Altered_By_The_Risk_Rules()
        {
            Scenario s = Arrange(riskLevel: Zava_risklevel.Low, dueInDays: 40);

            s.Pipeline.Service.Execute(Request(s.Action.Id.ToString()));

            zava_correctiveaction saved = Saved(s);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, saved.zava_status);
            Assert.Equal(Zava_risklevel.Low, saved.zava_risklevel);
            Assert.Equal(ZavaData.TodayUtc.AddDays(40), saved.zava_duedate.Value.Date);
            // CA-001/CA-002 do not run on it (none of their columns is sent); the PreOperation CorrectiveActionRulesPlugin
            // runs are CA-006 (status, note, completed on), which accepts it and keeps its completion date, and OBS-005's
            // reopen guard (status; Done: not checked). OBS-005's closing step runs PostOperation (amended 2026-12-24).
            PipelineExecutionEntry[] rules = s.Pipeline.ExecutionLog
                .Where(e => e.PluginTypeName == typeof(CorrectiveActionRulesPlugin).FullName && e.Stage == Vela.Constants.PluginStages.PreOperation)
                .ToArray();
            Assert.Equal(2, rules.Length);
            Assert.All(rules, run => Assert.Equal("Update", run.Message));
            Assert.Contains(s.Pipeline.ExecutionLog, e => e.Message == CompleteCorrectiveActionPlugin.UniqueName && e.HandlerInvoked);
        }

        [Fact]
        [Trait("Case", "CA-005/C9")]
        public void Definition_Is_A_Global_Public_Action_With_Its_Parameters()
        {
            CustomApiDefinition definition = new CompleteCorrectiveActionPlugin(string.Empty, string.Empty).GetCustomApiDefinition();

            Assert.Equal("zava_CompleteCorrectiveAction", definition.UniqueName);
            Assert.Equal("Complete corrective action", definition.DisplayName);
            Assert.DoesNotContain("TODO", definition.Description);
            Assert.False(definition.IsFunction);
            Assert.False(definition.IsBound);
            Assert.False(definition.IsPrivate);
            Assert.Equal(CustomApiAllowedCustomProcessingStepType.None, definition.AllowedCustomProcessingStepType);
            Assert.Equal(
                new[] { "CorrectiveActionId:System.String:False", "CompletionNote:System.String:False" },
                definition.InputParameters.Select(p => $"{p.Name}:{p.ParameterTypeName}:{p.IsOptional}").ToArray());
            Assert.Equal(
                new[] { "Status:System.String", "CompletedOn:System.DateTime", "ObservationClosed:System.Boolean" },
                definition.OutputParameters.Select(p => $"{p.Name}:{p.ParameterTypeName}").ToArray());
        }

        // zava-corrective-action-scope: the org's roles, teams and business units (ZavaOrg). The action is a Lyon one,
        // owned by the Lyon HSE lead in the Lyon business unit unless another owner is given.
        private static Scenario ArrangeOrg(ZavaOrg org, Guid caller, Guid? owner = null, Guid? ownerBu = null, bool sharedWithLyonTeam = false)
        {
            zava_observation observation = org.Observation(org.Lyon);
            zava_correctiveaction action = org.Action(observation, owner ?? org.LyonLead, ownerBu ?? org.LyonBu, 5, "Fix the oil leak");
            PluginPipeline pipeline = org.Pipeline(caller, out _)
                .Register<CompleteCorrectiveActionPlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(observation)
                .Seed(action);
            if (sharedWithLyonTeam)
            {
                pipeline.WithSharedRecord(action.ToEntityReference(), org.LyonTeam.ToEntityReference(), AccessRights.ReadAccess | AccessRights.WriteAccess);
            }

            return new Scenario { Pipeline = pipeline, Observation = observation, Action = action };
        }

        private static void AssertDone(Scenario s, OrganizationResponse response)
        {
            Assert.Equal("Done", response.Results[CompleteCorrectiveActionPlugin.StatusProperty]);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Done, Saved(s).zava_status);
        }

        [Fact]
        [Trait("Case", "CA-005/C10")]
        public void A_Field_Worker_Is_Refused_Before_Any_Read_Or_Write()
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeOrg(org, org.FieldWorker);

            InvalidPluginExecutionException ex = Refused(s, Request(s.Action.Id.ToString()));

            Assert.Equal("You do not have access to corrective actions.", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "CA-005/C11")]
        public void A_Site_Supervisor_Of_The_Site_Completes_An_Action_They_Do_Not_Own()
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeOrg(org, org.LyonSupervisor);

            AssertDone(s, s.Pipeline.Service.Execute(Request(s.Action.Id.ToString())));
        }

        [Fact]
        [Trait("Case", "CA-005/C12")]
        public void A_Site_Supervisor_Of_Another_Site_Is_Refused()
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeOrg(org, org.RotterdamSupervisor);

            InvalidPluginExecutionException ex = Refused(s, Request(s.Action.Id.ToString()));

            Assert.Equal($"Corrective action {s.Action.Id} does not exist or you cannot read it.", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Theory]
        [Trait("Case", "CA-005/C13")]
        [InlineData(zava_correctiveaction.zava_statusOptionSet.Open)]
        [InlineData(zava_correctiveaction.zava_statusOptionSet.Done)]
        public void A_Coordinator_Who_Can_Write_It_But_Neither_Owns_It_Nor_Supervises_The_Site_Is_Refused(zava_correctiveaction.zava_statusOptionSet status)
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeOrg(org, org.LyonCoordinator);

            // A Done action has a completion note and a completion date (CA-006), so the arranging update sends a note.
            var arrange = new zava_correctiveaction { Id = s.Action.Id, zava_status = status };
            if (status == zava_correctiveaction.zava_statusOptionSet.Done)
            {
                arrange.zava_completionnote = "Closed earlier.";
            }

            s.Pipeline.Service.Update(arrange);
            zava_correctiveaction before = Saved(s);

            InvalidPluginExecutionException ex = Refused(s, Request(s.Action.Id.ToString()));

            Assert.Equal("Only the owner of this corrective action or a site supervisor of its site can complete it.", ex.Message);
            AssertRejectTraced(s, ex);
            zava_correctiveaction after = Saved(s);
            Assert.Equal(status, after.zava_status);
            Assert.Equal(before.zava_completionnote, after.zava_completionnote);
            Assert.Equal(before.zava_completedon, after.zava_completedon);
        }

        [Fact]
        [Trait("Case", "CA-005/C14")]
        public void The_Owner_Completes_Their_Action()
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeOrg(org, org.LyonLead);

            AssertDone(s, s.Pipeline.Service.Execute(Request(s.Action.Id.ToString())));
        }

        [Theory]
        [Trait("Case", "CA-005/C15")]
        [InlineData(true)]
        [InlineData(false)]
        public void A_Site_Supervisor_Completes_A_Root_Owned_Action_Only_Once_Shared_With_The_Site_Team(bool shared)
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeOrg(org, org.LyonSupervisor, org.RootLead, org.RootBu, shared);

            if (shared)
            {
                AssertDone(s, s.Pipeline.Service.Execute(Request(s.Action.Id.ToString())));
            }
            else
            {
                InvalidPluginExecutionException ex = Refused(s, Request(s.Action.Id.ToString()));
                Assert.Equal($"Corrective action {s.Action.Id} does not exist or you cannot read it.", ex.Message);
                AssertUntouched(s);
            }
        }

        private static zava_observation.zava_statusOptionSet? ObservationStatus(Scenario s) =>
            s.Pipeline.GetAll(zava_observation.EntityLogicalNameValue).Single(e => e.Id == s.Observation.Id).ToEntity<zava_observation>().zava_status;

        [Fact]
        [Trait("Case", "CA-005/C16")]
        public void Completing_The_Last_Open_Action_Closes_The_Observation_And_Says_So()
        {
            Scenario s = Arrange();

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(s.Action.Id.ToString()));

            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, ObservationStatus(s));
            Assert.Equal(true, response.Results[CompleteCorrectiveActionPlugin.ObservationClosedProperty]);
        }

        [Fact]
        [Trait("Case", "CA-005/C17")]
        public void Another_Open_Action_Keeps_The_Observation_Triaged_And_ObservationClosed_False()
        {
            Scenario s = Arrange();
            s.Pipeline.Seed(ZavaData.CorrectiveAction(s.Observation, Me, 5, "Train the team"));

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(s.Action.Id.ToString()));

            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, ObservationStatus(s));
            Assert.Equal(false, response.Results[CompleteCorrectiveActionPlugin.ObservationClosedProperty]);
        }

        [Theory]
        [Trait("Case", "CA-005/C17")]
        [InlineData(zava_observation.zava_statusOptionSet.Duplicate)]
        [InlineData(zava_observation.zava_statusOptionSet.Closed)]
        public void ObservationClosed_Is_False_For_A_Duplicate_Or_Already_Closed_Observation(zava_observation.zava_statusOptionSet status)
        {
            zava_site site = ZavaData.Site(Guid.NewGuid());
            zava_observation observation = ZavaData.Observation(site, status, 4, 3);
            zava_correctiveaction action = ZavaData.CorrectiveAction(observation, Me, 5, riskLevel: Zava_risklevel.High);
            PluginPipeline pipeline = PluginPipeline.Empty()
                .WithCurrentUser(Me)
                .WithService<ICorrectiveActionAccessService>(new CorrectiveActionAccessFake())
                .Register<CompleteCorrectiveActionPlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(site, observation, action);
            var s = new Scenario { Pipeline = pipeline, Observation = observation, Action = action };

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(action.Id.ToString()));

            Assert.Equal(status, ObservationStatus(s));
            Assert.Equal(false, response.Results[CompleteCorrectiveActionPlugin.ObservationClosedProperty]);
        }

        [Fact]
        [Trait("Case", "CA-005/C18")]
        public void A_Caller_Without_Access_To_The_Observation_Still_Closes_It()
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeOrg(org, org.RootLead, org.RootLead, org.RootBu);

            // Given: the root HSE lead can neither read nor write the Lyon observation.
            Assert.ThrowsAny<Exception>(() => s.Pipeline.Service.Retrieve(zava_observation.EntityLogicalNameValue, s.Observation.Id, new Microsoft.Xrm.Sdk.Query.ColumnSet(true)));

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(s.Action.Id.ToString()));

            AssertDone(s, response);
            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, ObservationStatus(s));
            Assert.Equal(true, response.Results[CompleteCorrectiveActionPlugin.ObservationClosedProperty]);
        }
    }
}
