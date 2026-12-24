namespace Zava.Safety.Plugins.Tests.GlobalCustomApis
{
    using System;
    using System.Globalization;
    using System.Linq;
    using Microsoft.Crm.Sdk.Messages;
    using Microsoft.Xrm.Sdk;
    using Vela.CustomApi;
    using Vela.Testing;
    using Xunit;
    using Zava.Safety.Plugins.GlobalCustomApis;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>Acceptance tests of zava_GetMyCorrectiveActions (CA-003): the summary of the caller's Open actions.</summary>
    public sealed class GetMyCorrectiveActionsPluginTests
    {
        private static readonly Guid Me = Guid.NewGuid();

        private static readonly Guid Someone = Guid.NewGuid();

        private static (PluginPipeline Pipeline, zava_observation Observation) Arrange()
        {
            zava_site site = ZavaData.Site(Guid.NewGuid());
            zava_observation observation = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 4, 3);
            PluginPipeline pipeline = PluginPipeline.Empty()
                .WithCurrentUser(Me)
                .WithService<ICorrectiveActionAccessService>(new CorrectiveActionAccessFake())
                .Register<GetMyCorrectiveActionsPlugin>()
                .Seed(site)
                .Seed(observation);
            return (pipeline, observation);
        }

        private static OrganizationResponse Call(PluginPipeline pipeline) =>
            pipeline.Service.Execute(new OrganizationRequest(GetMyCorrectiveActionsPlugin.UniqueName));

        // A team-owned action (CA-003: only actions owned by the caller as a user are counted).
        private static zava_correctiveaction TeamOwned(zava_correctiveaction action)
        {
            action.OwnerId = new EntityReference("team", Guid.NewGuid());
            return action;
        }

        private static string Day(int offset) =>
            ZavaData.TodayUtc.AddDays(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        [Fact]
        [Trait("Case", "CA-003/C1")]
        public void Counts_Only_The_Callers_Open_Actions()
        {
            var (p, o) = Arrange();
            p.Seed(
                ZavaData.CorrectiveAction(o, Me, -1),
                ZavaData.CorrectiveAction(o, Me, 5),
                ZavaData.CorrectiveAction(o, Me, null),
                ZavaData.CorrectiveAction(o, Me, -30, status: zava_correctiveaction.zava_statusOptionSet.Done),
                ZavaData.CorrectiveAction(o, Someone, -10),
                TeamOwned(ZavaData.CorrectiveAction(o, Me, -10)));

            OrganizationResponse response = Call(p);

            Assert.Equal(3, response.Results[GetMyCorrectiveActionsPlugin.OpenCountProperty]);
            Assert.Equal(1, response.Results[GetMyCorrectiveActionsPlugin.OverdueCountProperty]);
            Assert.Equal(Day(5), response.Results[GetMyCorrectiveActionsPlugin.NextDueDateProperty]);
            Assert.Equal(string.Empty, response.Results[GetMyCorrectiveActionsPlugin.MessageProperty]);
        }

        [Fact]
        [Trait("Case", "CA-003/C2")]
        public void An_Action_Due_Today_Is_Not_Overdue()
        {
            var (p, o) = Arrange();
            p.Seed(ZavaData.CorrectiveAction(o, Me, 0));

            OrganizationResponse response = Call(p);

            Assert.Equal(1, response.Results[GetMyCorrectiveActionsPlugin.OpenCountProperty]);
            Assert.Equal(0, response.Results[GetMyCorrectiveActionsPlugin.OverdueCountProperty]);
            Assert.Equal(Day(0), response.Results[GetMyCorrectiveActionsPlugin.NextDueDateProperty]);
        }

        [Theory]
        [Trait("Case", "CA-003/C3")]
        [InlineData(false)]
        [InlineData(true)]
        public void Without_Open_Action_Returns_Zero_Zero_And_Empty(bool hasDoneAction)
        {
            var (p, o) = Arrange();
            if (hasDoneAction)
            {
                p.Seed(ZavaData.CorrectiveAction(o, Me, -3, status: zava_correctiveaction.zava_statusOptionSet.Done));
            }

            OrganizationResponse response = Call(p);

            Assert.Equal(0, response.Results[GetMyCorrectiveActionsPlugin.OpenCountProperty]);
            Assert.Equal(0, response.Results[GetMyCorrectiveActionsPlugin.OverdueCountProperty]);
            Assert.Equal(string.Empty, response.Results[GetMyCorrectiveActionsPlugin.NextDueDateProperty]);
        }

        [Fact]
        [Trait("Case", "CA-003/C4")]
        public void Open_Actions_Without_Due_Date_Give_No_Next_Due_Date()
        {
            var (p, o) = Arrange();
            p.Seed(ZavaData.CorrectiveAction(o, Me, null), ZavaData.CorrectiveAction(o, Me, null));

            OrganizationResponse response = Call(p);

            Assert.Equal(2, response.Results[GetMyCorrectiveActionsPlugin.OpenCountProperty]);
            Assert.Equal(0, response.Results[GetMyCorrectiveActionsPlugin.OverdueCountProperty]);
            Assert.Equal(string.Empty, response.Results[GetMyCorrectiveActionsPlugin.NextDueDateProperty]);
        }

        [Fact]
        [Trait("Case", "CA-003/C5")]
        public void Definition_Is_A_Global_Public_Action_Without_Input()
        {
            CustomApiDefinition definition = new GetMyCorrectiveActionsPlugin(string.Empty, string.Empty).GetCustomApiDefinition();

            Assert.Equal("zava_GetMyCorrectiveActions", definition.UniqueName);
            Assert.Equal("Get my corrective actions", definition.DisplayName);
            Assert.DoesNotContain("TODO", definition.Description);
            Assert.False(definition.IsFunction);
            Assert.False(definition.IsBound);
            Assert.False(definition.IsPrivate);
            Assert.Equal(CustomApiAllowedCustomProcessingStepType.None, definition.AllowedCustomProcessingStepType);
            Assert.Empty(definition.InputParameters);
            Assert.Equal(
                new[] { "OpenCount:System.Int32", "OverdueCount:System.Int32", "NextDueDate:System.String", "Message:System.String" },
                definition.OutputParameters.Select(p => $"{p.Name}:{p.ParameterTypeName}").ToArray());
        }

        [Fact]
        [Trait("Case", "CA-003/C11")]
        public void Next_Due_Date_Is_The_Earliest_Not_Overdue()
        {
            var (p, o) = Arrange();
            p.Seed(ZavaData.CorrectiveAction(o, Me, -4), ZavaData.CorrectiveAction(o, Me, 7), ZavaData.CorrectiveAction(o, Me, 2));

            AssertSummary(Call(p), 3, 1, Day(2));
        }

        [Fact]
        [Trait("Case", "CA-003/C12")]
        public void An_Action_Due_Today_Is_The_Next_Due_Date_Before_Later_Ones()
        {
            var (p, o) = Arrange();
            p.Seed(ZavaData.CorrectiveAction(o, Me, -4), ZavaData.CorrectiveAction(o, Me, 0), ZavaData.CorrectiveAction(o, Me, 2));

            AssertSummary(Call(p), 3, 1, Day(0));
        }

        [Fact]
        [Trait("Case", "CA-003/C13")]
        public void When_Every_Dated_Open_Action_Is_Overdue_Next_Due_Date_Is_Empty()
        {
            var (p, o) = Arrange();
            p.Seed(ZavaData.CorrectiveAction(o, Me, -2), ZavaData.CorrectiveAction(o, Me, -5), ZavaData.CorrectiveAction(o, Me, null));

            AssertSummary(Call(p), 3, 2, string.Empty);
        }

        // zava-corrective-action-scope: the org's roles, teams and business units (ZavaOrg). Lyon: two Open actions of the
        // Lyon HSE lead (overdue by 1 day, due in 3 days) and a Done one; Rotterdam: one Open action due in 1 day.
        private static zava_correctiveaction[] SeedSites(ZavaOrg org, PluginPipeline p)
        {
            zava_observation lyon = org.Observation(org.Lyon);
            zava_observation rotterdam = org.Observation(org.Rotterdam);
            zava_correctiveaction[] actions =
            {
                org.Action(lyon, org.LyonLead, org.LyonBu, -1, "Lyon overdue"),
                org.Action(lyon, org.LyonLead, org.LyonBu, 3, "Lyon due in 3 days"),
                org.Action(rotterdam, org.RotterdamLead, org.RotterdamBu, 1, "Rotterdam due tomorrow"),
            };
            zava_correctiveaction done = org.Action(lyon, org.LyonLead, org.LyonBu, -9, "Lyon done");
            done.zava_status = zava_correctiveaction.zava_statusOptionSet.Done;
            p.Register<GetMyCorrectiveActionsPlugin>().Seed(lyon, rotterdam).Seed(actions).Seed(done);
            return actions;
        }

        private static void AssertSummary(OrganizationResponse response, int open, int overdue, string next, string message = "")
        {
            Assert.Equal(open, response.Results[GetMyCorrectiveActionsPlugin.OpenCountProperty]);
            Assert.Equal(overdue, response.Results[GetMyCorrectiveActionsPlugin.OverdueCountProperty]);
            Assert.Equal(next, response.Results[GetMyCorrectiveActionsPlugin.NextDueDateProperty]);
            Assert.Equal(message, response.Results[GetMyCorrectiveActionsPlugin.MessageProperty]);
        }

        [Fact]
        [Trait("Case", "CA-003/C6")]
        public void A_Field_Worker_Gets_Empty_Counts_And_A_Message_Without_Error()
        {
            var org = new ZavaOrg();
            PluginPipeline p = org.Pipeline(org.FieldWorker, out CorrectiveActionAccessFake access);
            SeedSites(org, p);

            OrganizationResponse response = Call(p);

            AssertSummary(response, 0, 0, string.Empty, "You do not have access to corrective actions.");
            Assert.Equal(new[] { org.FieldWorker }, access.Asked.ToArray());
        }

        [Fact]
        [Trait("Case", "CA-003/C7")]
        public void A_Site_Supervisor_Counts_The_Open_Actions_Of_Their_Site()
        {
            var org = new ZavaOrg();
            PluginPipeline p = org.Pipeline(org.LyonSupervisor, out _);
            SeedSites(org, p);

            AssertSummary(Call(p), 2, 1, Day(3));
        }

        [Fact]
        [Trait("Case", "CA-003/C8")]
        public void A_Site_Supervisor_Of_Another_Site_Does_Not_Count_Them()
        {
            var org = new ZavaOrg();
            PluginPipeline p = org.Pipeline(org.RotterdamSupervisor, out _);
            SeedSites(org, p);

            AssertSummary(Call(p), 1, 0, Day(1));
        }

        [Fact]
        [Trait("Case", "CA-003/C9")]
        public void An_HSE_Lead_Counts_The_Actions_They_Own()
        {
            var org = new ZavaOrg();
            PluginPipeline p = org.Pipeline(org.LyonLead, out _);
            SeedSites(org, p);
            zava_observation other = org.Observation(org.Lyon);
            p.Seed(other).Seed(org.Action(other, org.LyonCoordinator, org.LyonBu, -5, "Another coordinator's"));

            AssertSummary(Call(p), 2, 1, Day(3));
        }

        [Theory]
        [Trait("Case", "CA-003/C10")]
        [InlineData(false, 2)]
        [InlineData(true, 3)]
        public void A_Site_Action_Owned_In_The_Root_Business_Unit_Counts_Only_Once_Shared_With_The_Site_Team(bool shared, int expected)
        {
            var org = new ZavaOrg();
            PluginPipeline p = org.Pipeline(org.LyonSupervisor, out _);
            SeedSites(org, p);
            zava_observation observation = org.Observation(org.Lyon);
            zava_correctiveaction rootOwned = org.Action(observation, org.RootLead, org.RootBu, 10, "Owned in the root BU");
            p.Seed(observation).Seed(rootOwned);
            if (shared)
            {
                p.WithSharedRecord(rootOwned.ToEntityReference(), org.LyonTeam.ToEntityReference(), AccessRights.ReadAccess | AccessRights.WriteAccess);
            }

            Assert.Equal(expected, Call(p).Results[GetMyCorrectiveActionsPlugin.OpenCountProperty]);
        }
    }
}
