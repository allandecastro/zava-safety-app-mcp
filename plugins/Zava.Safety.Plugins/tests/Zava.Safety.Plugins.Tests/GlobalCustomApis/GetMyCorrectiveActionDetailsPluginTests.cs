namespace Zava.Safety.Plugins.Tests.GlobalCustomApis
{
    using System;
    using System.Globalization;
    using System.Linq;
    using System.Runtime.Serialization.Json;
    using System.Text;
    using System.Xml;
    using System.Xml.Linq;
    using Microsoft.Xrm.Sdk;
    using Vela.CustomApi;
    using Vela.Testing;
    using Xunit;
    using Zava.Safety.Plugins.GlobalCustomApis;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Acceptance tests of zava_GetMyCorrectiveActionDetails (CA-004). ActionsJson is parsed back with the framework's
    /// strict JSON reader, so an invalid document fails the test, and each item's keys, order and types are checked.
    /// </summary>
    public sealed class GetMyCorrectiveActionDetailsPluginTests
    {
        private static readonly Guid Me = Guid.NewGuid();

        private static readonly Guid Someone = Guid.NewGuid();

        private static readonly string[] ItemKeys =
        {
            "id", "title", "description", "observationId", "observationTitle", "siteName", "dueDate", "overdue", "riskLevel",
        };

        private sealed class Scenario
        {
            public PluginPipeline Pipeline { get; set; }

            public zava_site Site { get; set; }

            public zava_observation Observation { get; set; }
        }

        private static Scenario Arrange()
        {
            zava_site site = ZavaData.NamedSite(ZavaData.Lyon);
            zava_observation observation = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 4, 3);
            PluginPipeline pipeline = PluginPipeline.Empty()
                .WithCurrentUser(Me)
                .WithService<ICorrectiveActionAccessService>(new CorrectiveActionAccessFake())
                .Register<GetMyCorrectiveActionDetailsPlugin>()
                .Seed(site)
                .Seed(observation);
            return new Scenario { Pipeline = pipeline, Site = site, Observation = observation };
        }

        private static OrganizationResponse Call(Scenario s) =>
            s.Pipeline.Service.Execute(new OrganizationRequest(GetMyCorrectiveActionDetailsPlugin.UniqueName));

        // The items of ActionsJson, read with the strict JSON reader of the framework (throws on invalid JSON).
        private static XElement[] Items(OrganizationResponse response)
        {
            string json = (string)response.Results[GetMyCorrectiveActionDetailsPlugin.ActionsJsonProperty];
            using (XmlDictionaryReader reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), XmlDictionaryReaderQuotas.Max))
            {
                XElement root = XElement.Load(reader);
                Assert.Equal("array", (string)root.Attribute("type"));
                return root.Elements().ToArray();
            }
        }

        private static string Text(XElement item, string key)
        {
            XElement value = item.Element(key);
            Assert.NotNull(value);
            Assert.Equal("string", (string)value.Attribute("type"));
            return value.Value;
        }

        private static bool Flag(XElement item, string key)
        {
            XElement value = item.Element(key);
            Assert.NotNull(value);
            Assert.Equal("boolean", (string)value.Attribute("type"));
            return bool.Parse(value.Value);
        }

        private static string Day(int offset) =>
            ZavaData.TodayUtc.AddDays(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        [Fact]
        [Trait("Case", "CA-004/C1")]
        public void Lists_The_Callers_Open_Actions_Overdue_First_Then_By_Due_Date_No_Due_Date_Last()
        {
            Scenario s = Arrange();
            zava_observation o = s.Observation;
            s.Pipeline.Seed(
                ZavaData.CorrectiveAction(o, Me, -3, "Due 3 days ago"),
                ZavaData.CorrectiveAction(o, Me, 2, "Due in 2 days"),
                ZavaData.CorrectiveAction(o, Me, null, "No due date"),
                ZavaData.CorrectiveAction(o, Me, -10, "Due 10 days ago"),
                ZavaData.CorrectiveAction(o, Me, -20, "Done", zava_correctiveaction.zava_statusOptionSet.Done),
                ZavaData.CorrectiveAction(o, Someone, -30, "Someone else's"));

            XElement[] items = Items(Call(s));

            Assert.Equal(
                new[] { "Due 10 days ago", "Due 3 days ago", "Due in 2 days", "No due date" },
                items.Select(i => Text(i, "title")).ToArray());
            Assert.Equal(new[] { true, true, false, false }, items.Select(i => Flag(i, "overdue")).ToArray());
        }

        [Fact]
        [Trait("Case", "CA-004/C1")]
        public void Actions_With_The_Same_Due_Date_Come_By_Title_Then_Id()
        {
            Scenario s = Arrange();
            zava_observation o = s.Observation;
            // Fixed ids, the larger one seeded first, so the id tie-break is proven on every run (not by store order).
            zava_correctiveaction sameTitleA = ZavaData.CorrectiveAction(o, Me, 1, "Same title");
            sameTitleA.Id = new Guid("00000000-0000-0000-0000-000000000001");
            zava_correctiveaction sameTitleB = ZavaData.CorrectiveAction(o, Me, 1, "Same title");
            sameTitleB.Id = new Guid("00000000-0000-0000-0000-000000000002");
            s.Pipeline.Seed(
                ZavaData.CorrectiveAction(o, Me, null, "b no due date"),
                ZavaData.CorrectiveAction(o, Me, 1, "Zebra"),
                sameTitleB,
                ZavaData.CorrectiveAction(o, Me, null, "a no due date"),
                ZavaData.CorrectiveAction(o, Me, 1, "Apple"),
                sameTitleA,
                ZavaData.CorrectiveAction(o, Me, 1, "apple"));

            XElement[] items = Items(Call(s));

            // Ordinal: upper case before lower case.
            Assert.Equal(
                new[] { "Apple", "Same title", "Same title", "Zebra", "apple", "a no due date", "b no due date" },
                items.Select(i => Text(i, "title")).ToArray());
            Assert.Equal(
                new[] { sameTitleA.Id.ToString(), sameTitleB.Id.ToString() },
                items.Where(i => Text(i, "title") == "Same title").Select(i => Text(i, "id")).ToArray());
        }

        [Fact]
        [Trait("Case", "CA-004/C2")]
        public void Each_Item_Carries_The_Action_Its_Observation_And_Site()
        {
            Scenario s = Arrange();
            zava_correctiveaction action = ZavaData.CorrectiveAction(
                s.Observation, Me, -1, "Fix the oil leak", riskLevel: Zava_risklevel.High, description: "Replace the press 3 seal.");
            s.Pipeline.Seed(action);

            XElement item = Assert.Single(Items(Call(s)));

            Assert.Equal(ItemKeys, item.Elements().Select(e => e.Name.LocalName).ToArray());
            Assert.Equal(action.Id.ToString(), Text(item, "id"));
            Assert.Equal("Fix the oil leak", Text(item, "title"));
            Assert.Equal("Replace the press 3 seal.", Text(item, "description"));
            Assert.Equal(s.Observation.Id.ToString(), Text(item, "observationId"));
            Assert.Equal("Oil leak near press 3", Text(item, "observationTitle"));
            Assert.Equal(ZavaData.Lyon, Text(item, "siteName"));
            Assert.Equal(Day(-1), Text(item, "dueDate"));
            Assert.True(Flag(item, "overdue"));
            Assert.Equal("High", Text(item, "riskLevel"));
        }

        [Fact]
        [Trait("Case", "CA-004/C2")]
        public void Missing_Description_Due_Date_And_Risk_Level_Are_Empty_Strings()
        {
            Scenario s = Arrange();
            s.Pipeline.Seed(ZavaData.CorrectiveAction(s.Observation, Me, null));

            XElement item = Assert.Single(Items(Call(s)));

            Assert.Equal(ItemKeys, item.Elements().Select(e => e.Name.LocalName).ToArray());
            Assert.Equal(string.Empty, Text(item, "description"));
            Assert.Equal(string.Empty, Text(item, "dueDate"));
            Assert.False(Flag(item, "overdue"));
            Assert.Equal(string.Empty, Text(item, "riskLevel"));
        }

        [Theory]
        [Trait("Case", "CA-004/C2")]
        [InlineData(Zava_risklevel.Low, "Low")]
        [InlineData(Zava_risklevel.Medium, "Medium")]
        [InlineData(Zava_risklevel.Critical, "Critical")]
        public void Risk_Level_Is_The_English_Label(Zava_risklevel level, string label)
        {
            Scenario s = Arrange();
            s.Pipeline.Seed(ZavaData.CorrectiveAction(s.Observation, Me, 1, riskLevel: level));

            Assert.Equal(label, Text(Assert.Single(Items(Call(s))), "riskLevel"));
        }

        [Fact]
        [Trait("Case", "CA-004/C3")]
        public void Returns_At_Most_50_Actions_The_First_In_Order()
        {
            Scenario s = Arrange();
            for (int i = 0; i < 55; i++)
            {
                s.Pipeline.Seed(ZavaData.CorrectiveAction(s.Observation, Me, i, $"Action {i:D2}"));
            }

            XElement[] items = Items(Call(s));

            Assert.Equal(50, items.Length);
            Assert.Equal(Enumerable.Range(0, 50).Select(i => $"Action {i:D2}").ToArray(), items.Select(i => Text(i, "title")).ToArray());
        }

        [Fact]
        [Trait("Case", "CA-004/C4")]
        public void Without_Open_Action_Returns_An_Empty_Array()
        {
            Scenario s = Arrange();
            s.Pipeline.Seed(ZavaData.CorrectiveAction(s.Observation, Me, 1, status: zava_correctiveaction.zava_statusOptionSet.Done));

            OrganizationResponse response = Call(s);

            Assert.Equal("[]", response.Results[GetMyCorrectiveActionDetailsPlugin.ActionsJsonProperty]);
        }

        [Fact]
        [Trait("Case", "CA-004/C5")]
        public void Texts_Are_Escaped_Into_Valid_Json()
        {
            Scenario s = Arrange();
            const string title = "Fix \"press 3\" C:\\line\\2";
            const string description = "Line 1\r\nLine 2\tTabbed \u0001 / naïve café résumé";
            s.Pipeline.Seed(ZavaData.CorrectiveAction(s.Observation, Me, 1, title, description: description));

            XElement item = Assert.Single(Items(Call(s)));

            Assert.Equal(title, Text(item, "title"));
            Assert.Equal(description, Text(item, "description"));
        }

        [Theory]
        [Trait("Case", "CA-004/C6")]
        [InlineData(true, "https://default.example", "https://value.example", "https://value.example")]
        [InlineData(true, "https://default.example", null, "https://default.example")]
        [InlineData(true, null, null, "")]
        [InlineData(false, null, null, "")]
        public void AppRecordBaseUrl_Is_The_Value_Else_The_Default_Else_Empty(bool defined, string defaultValue, string value, string expected)
        {
            Scenario s = Arrange();
            if (defined)
            {
                s.Pipeline.Seed(ZavaData.EnvironmentVariable(GetMyCorrectiveActionDetailsPlugin.AppRecordBaseUrlVariable, defaultValue, value));
            }

            s.Pipeline.Seed(ZavaData.EnvironmentVariable("zava_OtherVariable", "https://other.example", "https://other-value.example"));

            OrganizationResponse response = Call(s);

            Assert.Equal(expected, response.Results[GetMyCorrectiveActionDetailsPlugin.AppRecordBaseUrlProperty]);
        }

        // CA-004/C8: the counts are over every Open action of the caller, not only the 50 listed, and equal what
        // zava_GetMyCorrectiveActions returns for the same data (the two APIs share the computation).
        [Fact]
        [Trait("Case", "CA-004/C8")]
        public void Counts_Cover_All_Open_Actions_And_Match_GetMyCorrectiveActions()
        {
            Scenario s = Arrange();
            zava_observation o = s.Observation;
            s.Pipeline.Register<GetMyCorrectiveActionsPlugin>();
            s.Pipeline.Seed(ZavaData.CorrectiveAction(o, Me, -3), ZavaData.CorrectiveAction(o, Me, -1));
            for (int i = 0; i < 53; i++)
            {
                s.Pipeline.Seed(ZavaData.CorrectiveAction(o, Me, i % 2 == 0 ? i : (int?)null));
            }

            zava_correctiveaction teamOwned = ZavaData.CorrectiveAction(o, Me, -20);
            teamOwned.OwnerId = new EntityReference("team", Guid.NewGuid());
            s.Pipeline.Seed(
                ZavaData.CorrectiveAction(o, Me, -30, status: zava_correctiveaction.zava_statusOptionSet.Done),
                ZavaData.CorrectiveAction(o, Someone, -10),
                teamOwned);

            OrganizationResponse details = Call(s);
            OrganizationResponse summary = s.Pipeline.Service.Execute(new OrganizationRequest(GetMyCorrectiveActionsPlugin.UniqueName));

            Assert.Equal(50, Items(details).Length);
            Assert.Equal(55, details.Results[GetMyCorrectiveActionDetailsPlugin.OpenCountProperty]);
            Assert.Equal(2, details.Results[GetMyCorrectiveActionDetailsPlugin.OverdueCountProperty]);
            Assert.Equal(Day(0), details.Results[GetMyCorrectiveActionDetailsPlugin.NextDueDateProperty]);
            Assert.Equal(summary.Results[GetMyCorrectiveActionsPlugin.OpenCountProperty], details.Results[GetMyCorrectiveActionDetailsPlugin.OpenCountProperty]);
            Assert.Equal(summary.Results[GetMyCorrectiveActionsPlugin.OverdueCountProperty], details.Results[GetMyCorrectiveActionDetailsPlugin.OverdueCountProperty]);
            Assert.Equal(summary.Results[GetMyCorrectiveActionsPlugin.NextDueDateProperty], details.Results[GetMyCorrectiveActionDetailsPlugin.NextDueDateProperty]);
        }

        // CA-004/C11: NextDueDate skips the overdue actions, the same value as zava_GetMyCorrectiveActions (shared summary).
        [Theory]
        [Trait("Case", "CA-004/C11")]
        [InlineData(new[] { -2, 6, 4 }, 1, 4)]
        [InlineData(new[] { -2, -6 }, 2, null)]
        public void Next_Due_Date_Is_The_Earliest_Not_Overdue_And_Matches_GetMyCorrectiveActions(int[] dueOffsets, int overdue, int? next)
        {
            Scenario s = Arrange();
            s.Pipeline.Register<GetMyCorrectiveActionsPlugin>();
            foreach (int offset in dueOffsets)
            {
                s.Pipeline.Seed(ZavaData.CorrectiveAction(s.Observation, Me, offset));
            }

            OrganizationResponse details = Call(s);
            OrganizationResponse summary = s.Pipeline.Service.Execute(new OrganizationRequest(GetMyCorrectiveActionsPlugin.UniqueName));

            Assert.Equal(next.HasValue ? Day(next.Value) : string.Empty, details.Results[GetMyCorrectiveActionDetailsPlugin.NextDueDateProperty]);
            Assert.Equal(overdue, details.Results[GetMyCorrectiveActionDetailsPlugin.OverdueCountProperty]);
            Assert.Equal(dueOffsets.Length, details.Results[GetMyCorrectiveActionDetailsPlugin.OpenCountProperty]);
            Assert.Equal(summary.Results[GetMyCorrectiveActionsPlugin.NextDueDateProperty], details.Results[GetMyCorrectiveActionDetailsPlugin.NextDueDateProperty]);
            Assert.Equal(summary.Results[GetMyCorrectiveActionsPlugin.OverdueCountProperty], details.Results[GetMyCorrectiveActionDetailsPlugin.OverdueCountProperty]);
        }

        [Fact]
        [Trait("Case", "CA-004/C8")]
        public void Without_Open_Action_The_Counts_Are_Zero_Zero_And_Empty()
        {
            Scenario s = Arrange();
            s.Pipeline.Seed(ZavaData.CorrectiveAction(s.Observation, Me, -2, status: zava_correctiveaction.zava_statusOptionSet.Done));

            OrganizationResponse response = Call(s);

            Assert.Equal(0, response.Results[GetMyCorrectiveActionDetailsPlugin.OpenCountProperty]);
            Assert.Equal(0, response.Results[GetMyCorrectiveActionDetailsPlugin.OverdueCountProperty]);
            Assert.Equal(string.Empty, response.Results[GetMyCorrectiveActionDetailsPlugin.NextDueDateProperty]);
        }

        [Fact]
        [Trait("Case", "CA-004/C7")]
        public void Definition_Is_A_Global_Public_Action_Without_Input()
        {
            CustomApiDefinition definition = new GetMyCorrectiveActionDetailsPlugin(string.Empty, string.Empty).GetCustomApiDefinition();

            Assert.Equal("zava_GetMyCorrectiveActionDetails", definition.UniqueName);
            Assert.Equal("Get my corrective action details", definition.DisplayName);
            Assert.DoesNotContain("TODO", definition.Description);
            Assert.False(definition.IsFunction);
            Assert.False(definition.IsBound);
            Assert.False(definition.IsPrivate);
            Assert.Equal(CustomApiAllowedCustomProcessingStepType.None, definition.AllowedCustomProcessingStepType);
            Assert.Empty(definition.InputParameters);
            Assert.Equal(
                new[]
                {
                    "ActionsJson:System.String", "AppRecordBaseUrl:System.String", "OpenCount:System.Int32", "OverdueCount:System.Int32",
                    "NextDueDate:System.String", "Message:System.String",
                },
                definition.OutputParameters.Select(p => $"{p.Name}:{p.ParameterTypeName}").ToArray());
        }

        [Fact]
        [Trait("Case", "CA-004/C9")]
        public void A_Field_Worker_Gets_An_Empty_List_A_Message_And_The_Base_Url_Without_Error()
        {
            var org = new ZavaOrg();
            PluginPipeline p = org.Pipeline(org.FieldWorker, out _);
            zava_observation lyon = org.Observation(org.Lyon);
            p.Register<GetMyCorrectiveActionDetailsPlugin>()
                .Seed(ZavaData.EnvironmentVariable(GetMyCorrectiveActionDetailsPlugin.AppRecordBaseUrlVariable, "https://default.example", "https://app.example"))
                .Seed(lyon)
                .Seed(org.Action(lyon, org.LyonLead, org.LyonBu, -1, "Lyon overdue"));

            OrganizationResponse response = p.Service.Execute(new OrganizationRequest(GetMyCorrectiveActionDetailsPlugin.UniqueName));

            Assert.Equal("[]", response.Results[GetMyCorrectiveActionDetailsPlugin.ActionsJsonProperty]);
            Assert.Equal("https://app.example", response.Results[GetMyCorrectiveActionDetailsPlugin.AppRecordBaseUrlProperty]);
            Assert.Equal(0, response.Results[GetMyCorrectiveActionDetailsPlugin.OpenCountProperty]);
            Assert.Equal(0, response.Results[GetMyCorrectiveActionDetailsPlugin.OverdueCountProperty]);
            Assert.Equal(string.Empty, response.Results[GetMyCorrectiveActionDetailsPlugin.NextDueDateProperty]);
            Assert.Equal("You do not have access to corrective actions.", response.Results[GetMyCorrectiveActionDetailsPlugin.MessageProperty]);
        }

        [Fact]
        [Trait("Case", "CA-004/C10")]
        public void A_Site_Supervisor_Lists_Only_The_Actions_Of_Their_Site()
        {
            var org = new ZavaOrg();
            PluginPipeline p = org.Pipeline(org.LyonSupervisor, out _);
            zava_observation lyon = org.Observation(org.Lyon);
            zava_observation rotterdam = org.Observation(org.Rotterdam);
            p.Register<GetMyCorrectiveActionDetailsPlugin>()
                .Seed(lyon, rotterdam)
                .Seed(
                    org.Action(lyon, org.LyonLead, org.LyonBu, 3, "Lyon due in 3 days"),
                    org.Action(lyon, org.LyonLead, org.LyonBu, -1, "Lyon overdue"),
                    org.Action(rotterdam, org.RotterdamLead, org.RotterdamBu, -2, "Rotterdam overdue"));

            OrganizationResponse response = p.Service.Execute(new OrganizationRequest(GetMyCorrectiveActionDetailsPlugin.UniqueName));
            XElement[] items = Items(response);

            Assert.Equal(new[] { "Lyon overdue", "Lyon due in 3 days" }, items.Select(i => Text(i, "title")).ToArray());
            Assert.All(items, i => Assert.Equal(ZavaData.Lyon, Text(i, "siteName")));
            Assert.Equal(2, response.Results[GetMyCorrectiveActionDetailsPlugin.OpenCountProperty]);
            Assert.Equal(1, response.Results[GetMyCorrectiveActionDetailsPlugin.OverdueCountProperty]);
            Assert.Equal(Day(3), response.Results[GetMyCorrectiveActionDetailsPlugin.NextDueDateProperty]);
            Assert.Equal(string.Empty, response.Results[GetMyCorrectiveActionDetailsPlugin.MessageProperty]);
        }
    }
}
