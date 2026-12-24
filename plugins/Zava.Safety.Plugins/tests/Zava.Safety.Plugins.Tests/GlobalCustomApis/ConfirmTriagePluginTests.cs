namespace Zava.Safety.Plugins.Tests.GlobalCustomApis
{
    using System;
    using System.Linq;
    using Microsoft.Crm.Sdk.Messages;
    using Microsoft.Xrm.Sdk;
    using Vela.CustomApi;
    using Vela.Testing;
    using Xunit;
    using Zava.Safety.Plugins.GlobalCustomApis;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Plugins.zava_correctiveaction.Plugins;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Acceptance tests of zava_ConfirmTriage (OBS-001). The pipeline registers <see cref="CorrectiveActionRulesPlugin"/>
    /// too, so the corrective action the API creates goes through CA-001 and CA-002 as on Dataverse.
    /// </summary>
    public sealed class ConfirmTriagePluginTests
    {
        private sealed class Scenario
        {
            public PluginPipeline Pipeline { get; set; }

            public Guid HseLead { get; set; }

            public zava_site Site { get; set; }

            public zava_observation Observation { get; set; }

            /// <summary>The area of the observation (null when arranged without area).</summary>
            public zava_area Area { get; set; }

            /// <summary>The owner team "&lt;site name&gt; team" of the site (null when arranged without one).</summary>
            public Team SiteTeam { get; set; }
        }

        // By default the observation has an area of its site and an equipment, as a triage needs both (OBS-001/C14,
        // OBS-001/C19), and the type, event date and description of ZavaData.Observation (OBS-001/C21).
        private static Scenario Arrange(
            bool siteHasHseLead = true,
            zava_observation.zava_statusOptionSet status = zava_observation.zava_statusOptionSet.New,
            bool hasArea = true,
            int siteOwnerTeams = 1,
            bool hasEquipment = true,
            Action<zava_observation> shape = null)
        {
            Guid lead = Guid.NewGuid();
            zava_site site = ZavaData.Site(siteHasHseLead ? lead : (Guid?)null);
            zava_observation observation = ZavaData.Observation(site, status);
            if (hasEquipment)
            {
                observation.zava_equipment = zava_observation.zava_equipmentOptionSet.Press;
            }

            shape?.Invoke(observation);
            zava_area area = hasArea ? ZavaData.Area(site) : null;
            PluginPipeline pipeline = PluginPipeline.Empty()
                .Register<ConfirmTriagePlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(site);
            if (area != null)
            {
                observation.zava_area = area.ToEntityReference();
                pipeline.Seed(area);
            }

            pipeline.Seed(observation);

            // OBS-001: the triage shares the action with the owner team of the site (SITE-002 naming).
            Team siteTeam = null;
            for (int i = 0; i < siteOwnerTeams; i++)
            {
                siteTeam = ZavaData.OwnerTeam(site.zava_name + " team");
                pipeline.Seed(siteTeam);
            }

            return new Scenario { Pipeline = pipeline, HseLead = lead, Site = site, Observation = observation, Area = area, SiteTeam = siteTeam };
        }

        private static OrganizationRequest Request(
            string observationId,
            int severity = 4,
            int likelihood = 3,
            string title = "Fix the oil leak",
            string description = "Replace the press 3 seal.",
            string duplicateOfId = null,
            string areaId = null,
            string equipment = null)
        {
            var request = new OrganizationRequest(ConfirmTriagePlugin.UniqueName);
            request[ConfirmTriagePlugin.ObservationIdParameter] = observationId;
            request[ConfirmTriagePlugin.SeverityParameter] = severity;
            request[ConfirmTriagePlugin.LikelihoodParameter] = likelihood;
            request[ConfirmTriagePlugin.ActionTitleParameter] = title;
            if (description != null)
            {
                request[ConfirmTriagePlugin.ActionDescriptionParameter] = description;
            }

            if (duplicateOfId != null)
            {
                request[ConfirmTriagePlugin.DuplicateOfIdParameter] = duplicateOfId;
            }

            if (areaId != null)
            {
                request[ConfirmTriagePlugin.AreaIdParameter] = areaId;
            }

            if (equipment != null)
            {
                request[ConfirmTriagePlugin.EquipmentParameter] = equipment;
            }

            return request;
        }

        private static zava_observation Saved(Scenario s, Guid id) =>
            s.Pipeline.GetAll(zava_observation.EntityLogicalNameValue).Single(e => e.Id == id).ToEntity<zava_observation>();

        private static zava_correctiveaction[] Actions(Scenario s) =>
            s.Pipeline.GetAll(zava_correctiveaction.EntityLogicalNameValue).Select(e => e.ToEntity<zava_correctiveaction>()).ToArray();

        // Every refusal is traced "ZAVA-REJECT <reason>" before the exception (dispatcher decision).
        private static void AssertRejectTraced(Scenario s, InvalidPluginExecutionException ex) =>
            Assert.Contains("ZAVA-REJECT " + ex.Message, s.Pipeline.Trace.Output);

        private static void AssertUntouched(Scenario s)
        {
            zava_observation saved = Saved(s, s.Observation.Id);
            Assert.Equal(s.Observation.zava_status, saved.zava_status);
            Assert.Null(saved.zava_severity);
            Assert.Null(saved.zava_likelihood);
            Assert.Null(saved.zava_risklevel);
            Assert.Null(saved.zava_duplicateof);
            Assert.Equal(s.Observation.zava_area?.Id, saved.zava_area?.Id);
            Assert.Equal(s.Observation.zava_equipment, saved.zava_equipment);
            Assert.Empty(Actions(s));
        }

        // OBS-001 AreaId: the area chosen in the triage card is written with the triage, after the same checks.
        private static zava_area SeedArea(Scenario s, zava_site site)
        {
            zava_area area = ZavaData.Area(site);
            s.Pipeline.Seed(area);
            return area;
        }

        [Fact]
        [Trait("Case", "OBS-001/C12")]
        public void Triage_With_AreaId_Writes_The_Area_With_The_Triage()
        {
            Scenario s = Arrange(hasArea: false);
            zava_area area = SeedArea(s, s.Site);

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), areaId: area.Id.ToString()));

            zava_observation saved = Saved(s, s.Observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, saved.zava_status);
            Assert.Equal(area.Id, saved.zava_area.Id);
            Assert.Single(Actions(s));
        }

        [Theory]
        [Trait("Case", "OBS-001/C12")]
        [InlineData(null)]
        [InlineData("  ")]
        public void Triage_Without_AreaId_Keeps_The_Existing_Area(string areaId)
        {
            Scenario s = Arrange();

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), areaId: areaId));

            Assert.Equal(s.Area.Id, Saved(s, s.Observation.Id).zava_area.Id);
            Assert.Single(Actions(s));
        }

        [Fact]
        [Trait("Case", "OBS-001/C12")]
        public void Triage_With_AreaId_Replaces_An_Existing_Area()
        {
            Scenario s = Arrange();
            zava_area other = SeedArea(s, s.Site);

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), areaId: other.Id.ToString()));

            Assert.Equal(other.Id, Saved(s, s.Observation.Id).zava_area.Id);
            Assert.Single(Actions(s));
        }

        [Fact]
        [Trait("Case", "OBS-001/C13")]
        public void Rejects_An_AreaId_That_Is_Not_A_Guid_And_Writes_Nothing()
        {
            Scenario s = Arrange(hasArea: false);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), areaId: "abc")));

            Assert.Contains("AreaId 'abc' is not a valid GUID", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C13")]
        public void Rejects_An_Unknown_AreaId_And_Writes_Nothing()
        {
            Scenario s = Arrange(hasArea: false);
            Guid unknown = Guid.NewGuid();

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), areaId: unknown.ToString())));

            Assert.Contains($"area {unknown} does not exist", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C13")]
        public void Rejects_An_Area_Of_Another_Site_And_Writes_Nothing()
        {
            Scenario s = Arrange(hasArea: false);
            zava_site other = ZavaData.NamedSite(ZavaData.Rotterdam);
            s.Pipeline.Seed(other);
            zava_area area = SeedArea(s, other);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), areaId: area.Id.ToString())));

            Assert.Contains("does not belong to the site of the observation", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C13")]
        public void Rejects_An_Inactive_Area_And_Writes_Nothing()
        {
            Scenario s = Arrange(hasArea: false);
            zava_area area = ZavaData.Area(s.Site);
            area.statecode = zava_area.statecodeOptionSet.Inactive;
            s.Pipeline.Seed(area);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), areaId: area.Id.ToString())));

            Assert.Contains("is inactive", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C13")]
        public void Rejects_An_Area_Without_Site_And_Writes_Nothing()
        {
            Scenario s = Arrange(hasArea: false);
            zava_area area = ZavaData.Area(s.Site);
            area.zava_site = null;
            s.Pipeline.Seed(area);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), areaId: area.Id.ToString())));

            Assert.Contains("does not belong to the site of the observation", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C12")]
        public void Duplicate_Ignores_AreaId()
        {
            Scenario s = Arrange();
            zava_observation original = ZavaData.Observation(s.Site);
            s.Pipeline.Seed(original);
            zava_area area = SeedArea(s, s.Site);

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), duplicateOfId: original.Id.ToString(), areaId: area.Id.ToString()));

            zava_observation saved = Saved(s, s.Observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, saved.zava_status);
            Assert.Equal(s.Area.Id, saved.zava_area.Id);
        }

        // OBS-001/C14 (2026-12-23): a triage needs an area, from the observation or from AreaId, so the chat path
        // refuses what the triage card blocks. A duplicate needs no area.
        [Theory]
        [Trait("Case", "OBS-001/C14")]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void Rejects_A_Triage_Without_Area_And_Without_AreaId_And_Writes_Nothing(string areaId)
        {
            Scenario s = Arrange(hasArea: false);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), areaId: areaId)));

            Assert.Contains("has no area", ex.Message);
            Assert.Contains("AreaId", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C14")]
        public void Duplicate_Is_Allowed_Without_Area()
        {
            Scenario s = Arrange(hasArea: false);
            zava_observation original = ZavaData.Observation(s.Site);
            s.Pipeline.Seed(original);

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), duplicateOfId: original.Id.ToString()));

            zava_observation saved = Saved(s, s.Observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, saved.zava_status);
            Assert.Null(saved.zava_area);
            Assert.Equal("Duplicate", response[ConfirmTriagePlugin.StatusProperty]);
            Assert.Empty(Actions(s));
        }

        // OBS-001/C19: a triage needs an equipment, the observation's own or the Equipment input, as it needs an area.
        [Theory]
        [Trait("Case", "OBS-001/C19")]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void Rejects_A_Triage_Without_Equipment_And_Without_Equipment_Input_And_Writes_Nothing(string equipment)
        {
            Scenario s = Arrange(hasEquipment: false);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), equipment: equipment)));

            Assert.Equal("The observation has no equipment. Choose the equipment of the observation (Equipment) before confirming the triage.", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C19")]
        public void Duplicate_Is_Allowed_Without_Equipment()
        {
            Scenario s = Arrange(hasArea: false, hasEquipment: false);
            zava_observation original = ZavaData.Observation(s.Site);
            s.Pipeline.Seed(original);

            OrganizationResponse response = s.Pipeline.Service.Execute(
                Request(s.Observation.Id.ToString(), duplicateOfId: original.Id.ToString(), equipment: "Scaffolding"));

            zava_observation saved = Saved(s, s.Observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, saved.zava_status);
            Assert.Null(saved.zava_equipment);
            Assert.Equal("Duplicate", response[ConfirmTriagePlugin.StatusProperty]);
            Assert.Empty(Actions(s));
        }

        // OBS-001/C20: the Equipment input is a choice label of zava_equipment, matched trimmed and case-insensitive.
        [Theory]
        [Trait("Case", "OBS-001/C20")]
        [InlineData("Forklift", zava_observation.zava_equipmentOptionSet.Forklift)]
        [InlineData("Conveyor", zava_observation.zava_equipmentOptionSet.Conveyor)]
        [InlineData("Press", zava_observation.zava_equipmentOptionSet.Press)]
        [InlineData("Crane", zava_observation.zava_equipmentOptionSet.Crane)]
        [InlineData("Ladder", zava_observation.zava_equipmentOptionSet.Ladder)]
        [InlineData("Chemical storage", zava_observation.zava_equipmentOptionSet.Chemicalstorage)]
        [InlineData("Other", zava_observation.zava_equipmentOptionSet.Other)]
        [InlineData("  chemical STORAGE ", zava_observation.zava_equipmentOptionSet.Chemicalstorage)]
        public void Triage_With_Equipment_Writes_It_With_The_Triage(string label, zava_observation.zava_equipmentOptionSet expected)
        {
            Scenario s = Arrange(hasEquipment: false);

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), equipment: label));

            zava_observation saved = Saved(s, s.Observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, saved.zava_status);
            Assert.Equal(expected, saved.zava_equipment);
            Assert.Single(Actions(s));
        }

        [Fact]
        [Trait("Case", "OBS-001/C20")]
        public void Triage_With_Equipment_Replaces_The_Existing_One()
        {
            Scenario s = Arrange();

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), equipment: "Ladder"));

            Assert.Equal(zava_observation.zava_equipmentOptionSet.Ladder, Saved(s, s.Observation.Id).zava_equipment);
            Assert.Single(Actions(s));
        }

        [Theory]
        [Trait("Case", "OBS-001/C20")]
        [InlineData("Scaffolding")]
        [InlineData("Chemicalstorage")]
        [InlineData("100000004")]
        public void Rejects_An_Unknown_Equipment_And_Writes_Nothing(string equipment)
        {
            Scenario s = Arrange(hasEquipment: false);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), equipment: equipment)));

            Assert.Equal(
                $"The equipment '{equipment}' is not known. Use one of: Forklift, Conveyor, Press, Crane, Ladder, Chemical storage, Other.",
                ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        // OBS-001/C21: a triage needs the type, the event date and time and a description of the observation (OBS-004),
        // refused here before any write with a message about the triage rather than by OBS-004 on the update.
        [Fact]
        [Trait("Case", "OBS-001/C21")]
        public void Rejects_A_Triage_Of_An_Incomplete_Observation_Naming_The_Missing_Fields()
        {
            Scenario s = Arrange(shape: o =>
            {
                o.zava_type = null;
                o.zava_eventdatetime = null;
                o.zava_description = "   ";
            });

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString())));

            Assert.Equal(
                "The observation cannot be triaged yet. Missing: Type, Event date and time, Description. Complete the observation before confirming the triage.",
                ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C21")]
        public void Duplicate_Is_Allowed_For_An_Incomplete_Observation()
        {
            Scenario s = Arrange(shape: o =>
            {
                o.zava_type = null;
                o.zava_description = null;
            });
            zava_observation original = ZavaData.Observation(s.Site);
            s.Pipeline.Seed(original);

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), duplicateOfId: original.Id.ToString()));

            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, Saved(s, s.Observation.Id).zava_status);
        }

        [Fact]
        [Trait("Case", "OBS-001/C10")]
        public void Definition_Is_A_Global_Public_Action_With_Its_Parameters()
        {
            CustomApiDefinition definition = new ConfirmTriagePlugin(string.Empty, string.Empty).GetCustomApiDefinition();

            Assert.Equal("zava_ConfirmTriage", definition.UniqueName);
            Assert.False(definition.IsFunction);
            Assert.False(definition.IsBound);
            Assert.False(definition.IsPrivate);
            Assert.Equal(
                new[] { "ObservationId:False", "Severity:False", "Likelihood:False", "ActionTitle:False", "ActionDescription:True", "DuplicateOfId:True", "AreaId:True", "Equipment:True" },
                definition.InputParameters.Select(p => $"{p.Name}:{p.IsOptional}").ToArray());
            Assert.Equal(
                new[] { "CorrectiveActionId", "RiskLevel", "DueDate", "Status" },
                definition.OutputParameters.Select(p => p.Name).ToArray());
            Assert.Equal(
                new[] { "System.String", "System.Int32", "System.Int32", "System.String", "System.String", "System.String", "System.String", "System.String" },
                definition.InputParameters.Select(p => p.ParameterTypeName).ToArray());
            Assert.Equal(
                new[] { "System.String", "System.String", "System.DateTime", "System.String" },
                definition.OutputParameters.Select(p => p.ParameterTypeName).ToArray());
        }

        [Fact]
        [Trait("Case", "OBS-001/C1")]
        public void Triage_Updates_The_Observation_Creates_The_Action_And_Returns_It()
        {
            Scenario s = Arrange();
            DateTime expectedDue = ZavaData.TodayUtc.AddDays(14);

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString()));

            zava_observation saved = Saved(s, s.Observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, saved.zava_status);
            Assert.Equal(4, saved.zava_severity);
            Assert.Equal(3, saved.zava_likelihood);
            Assert.Equal(Zava_risklevel.High, saved.zava_risklevel);

            zava_correctiveaction action = Assert.Single(Actions(s));
            Assert.Equal("Fix the oil leak", action.zava_name);
            Assert.Equal("Replace the press 3 seal.", action.zava_description);
            Assert.Equal(s.Observation.Id, action.zava_observation.Id);
            Assert.Equal(Zava_risklevel.High, action.zava_risklevel);
            Assert.Equal(expectedDue, action.zava_duedate.Value.Date);
            Assert.Equal(zava_correctiveaction.zava_statusOptionSet.Open, action.zava_status);
            Assert.Equal(s.HseLead, action.OwnerId.Id);
            Assert.Equal("systemuser", action.OwnerId.LogicalName);

            Assert.Equal(action.Id.ToString(), response.Results[ConfirmTriagePlugin.CorrectiveActionIdProperty]);
            Assert.Equal("High", response.Results[ConfirmTriagePlugin.RiskLevelProperty]);
            Assert.Equal(expectedDue, ((DateTime)response.Results[ConfirmTriagePlugin.DueDateProperty]).Date);
            Assert.Equal("Triaged", response.Results[ConfirmTriagePlugin.StatusProperty]);

            // The rules plug-in ran on the created action (depth 2) and agreed with it.
            Assert.Contains(s.Pipeline.ExecutionLog, e => e.PluginTypeName == typeof(CorrectiveActionRulesPlugin).FullName && e.Message == "Create" && e.HandlerInvoked);
        }

        [Fact]
        [Trait("Case", "OBS-001/C1")]
        public void Triage_Without_Description_Creates_The_Action_Without_Description()
        {
            Scenario s = Arrange();

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), description: null));

            zava_correctiveaction action = Assert.Single(Actions(s));
            Assert.Null(action.zava_description);
        }

        [Theory]
        [Trait("Case", "OBS-001/C11")]
        [InlineData(1, 1, "Low", 60)]
        [InlineData(3, 3, "Medium", 30)]
        [InlineData(4, 3, "High", 14)]
        [InlineData(5, 5, "Critical", 3)]
        public void Triage_Returns_The_English_Risk_Label(int severity, int likelihood, string label, int days)
        {
            Scenario s = Arrange();

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), severity, likelihood));

            Assert.Equal(label, response.Results[ConfirmTriagePlugin.RiskLevelProperty]);
            Assert.Equal(ZavaData.TodayUtc.AddDays(days), ((DateTime)response.Results[ConfirmTriagePlugin.DueDateProperty]).Date);
        }

        [Fact]
        [Trait("Case", "OBS-001/C2")]
        public void Duplicate_Marks_The_Observation_And_Creates_No_Action()
        {
            Scenario s = Arrange();
            zava_observation original = ZavaData.Observation(s.Site, zava_observation.zava_statusOptionSet.Triaged, 4, 3);
            s.Pipeline.Seed(original);

            // Severity and likelihood out of range prove they are ignored in the duplicate branch.
            OrganizationResponse response = s.Pipeline.Service.Execute(
                Request(s.Observation.Id.ToString(), 9, 9, duplicateOfId: original.Id.ToString()));

            zava_observation saved = Saved(s, s.Observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, saved.zava_status);
            Assert.Equal(original.Id, saved.zava_duplicateof.Id);
            Assert.Null(saved.zava_severity);
            Assert.Null(saved.zava_risklevel);
            Assert.Empty(Actions(s));
            Assert.Equal("Duplicate", response.Results[ConfirmTriagePlugin.StatusProperty]);
            Assert.False(response.Results.Contains(ConfirmTriagePlugin.CorrectiveActionIdProperty) && response.Results[ConfirmTriagePlugin.CorrectiveActionIdProperty] != null);
            Assert.False(response.Results.Contains(ConfirmTriagePlugin.RiskLevelProperty) && response.Results[ConfirmTriagePlugin.RiskLevelProperty] != null);
            Assert.False(response.Results.Contains(ConfirmTriagePlugin.DueDateProperty) && response.Results[ConfirmTriagePlugin.DueDateProperty] != null);
        }

        [Fact]
        [Trait("Case", "OBS-001/C2")]
        public void Whitespace_DuplicateOfId_Counts_As_Not_Set()
        {
            Scenario s = Arrange();

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), duplicateOfId: "  "));

            Assert.Equal("Triaged", response.Results[ConfirmTriagePlugin.StatusProperty]);
            Assert.Single(Actions(s));
        }

        [Theory]
        [Trait("Case", "OBS-001/C3")]
        [InlineData("not-a-guid")]
        [InlineData("")]
        [InlineData("12345")]
        public void Rejects_An_ObservationId_That_Is_Not_A_Guid(string observationId)
        {
            Scenario s = Arrange();

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(observationId)));

            Assert.Contains("ObservationId", ex.Message);
            Assert.Contains("is not a valid GUID", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C4")]
        public void Rejects_An_Unknown_ObservationId()
        {
            Scenario s = Arrange();
            Guid unknown = Guid.NewGuid();

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(unknown.ToString())));

            Assert.Contains($"Observation {unknown} does not exist", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C5")]
        public void Rejects_A_DuplicateOfId_That_Is_Not_A_Guid()
        {
            Scenario s = Arrange();

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), duplicateOfId: "abc")));

            Assert.Contains("DuplicateOfId 'abc' is not a valid GUID", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C5")]
        public void Rejects_An_Unknown_DuplicateOfId()
        {
            Scenario s = Arrange();
            Guid unknown = Guid.NewGuid();

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), duplicateOfId: unknown.ToString())));

            Assert.Contains($"{unknown} given as DuplicateOfId does not exist", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C6")]
        public void Rejects_A_DuplicateOfId_Equal_To_The_ObservationId()
        {
            Scenario s = Arrange();

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), duplicateOfId: s.Observation.Id.ToString().ToUpperInvariant())));

            Assert.Contains("cannot be a duplicate of itself", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Theory]
        [Trait("Case", "OBS-001/C7")]
        [InlineData(zava_observation.zava_statusOptionSet.Triaged, "Triaged")]
        [InlineData(zava_observation.zava_statusOptionSet.Closed, "Closed")]
        [InlineData(zava_observation.zava_statusOptionSet.Duplicate, "Duplicate")]
        public void Rejects_An_Observation_That_Is_Not_New(zava_observation.zava_statusOptionSet status, string label)
        {
            Scenario s = Arrange(status: status);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString())));

            Assert.Contains($"Observation is already {label}", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C7")]
        public void Rejects_An_Observation_Without_Status()
        {
            Scenario s = Arrange();
            zava_observation noStatus = ZavaData.Observation(s.Site);
            noStatus.zava_status = null;
            s.Pipeline.Seed(noStatus);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(noStatus.Id.ToString())));

            Assert.Contains("Observation has no status", ex.Message);
            AssertRejectTraced(s, ex);
            Assert.Empty(Actions(s));
        }

        [Fact]
        [Trait("Case", "OBS-001/C7")]
        public void A_Repeated_Call_Is_Rejected_And_Keeps_A_Single_Action()
        {
            Scenario s = Arrange();
            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString()));

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString())));

            Assert.Contains("Observation is already Triaged", ex.Message);
            AssertRejectTraced(s, ex);
            Assert.Single(Actions(s));
        }

        [Theory]
        [Trait("Case", "OBS-001/C8")]
        [InlineData(0, 3)]
        [InlineData(6, 3)]
        [InlineData(3, 0)]
        [InlineData(3, 6)]
        public void Rejects_A_Pair_Outside_1_To_5_And_Writes_Nothing(int severity, int likelihood)
        {
            Scenario s = Arrange();

            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), severity, likelihood)));

            Assert.Contains("must be between 1 and 5", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C9")]
        public void Rejects_A_Site_Without_HSE_Lead_And_Writes_Nothing()
        {
            Scenario s = Arrange(siteHasHseLead: false);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString())));

            Assert.Contains("has no HSE lead", ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        // The principals a record is shared with (owner excluded), and their rights.
        private static PrincipalAccess[] SharesOf(PluginPipeline pipeline, EntityReference record) =>
            ((RetrieveSharedPrincipalsAndAccessResponse)pipeline.Service.Execute(
                new RetrieveSharedPrincipalsAndAccessRequest { Target = record })).PrincipalAccesses;

        [Fact]
        [Trait("Case", "OBS-001/C15")]
        public void Triage_Shares_The_New_Action_With_The_Site_Owner_Team_Read_And_Write_Only()
        {
            Scenario s = Arrange();

            OrganizationResponse response = s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString()));

            zava_correctiveaction action = Assert.Single(Actions(s));
            Assert.Equal(response.Results[ConfirmTriagePlugin.CorrectiveActionIdProperty], action.Id.ToString());
            Assert.Equal(s.HseLead, action.OwnerId.Id);
            PrincipalAccess share = Assert.Single(SharesOf(s.Pipeline, action.ToEntityReference()));
            Assert.Equal("team", share.Principal.LogicalName);
            Assert.Equal(s.SiteTeam.Id, share.Principal.Id);
            Assert.Equal(AccessRights.ReadAccess | AccessRights.WriteAccess, share.AccessMask);
        }

        [Fact]
        [Trait("Case", "OBS-001/C15")]
        public void Duplicate_Shares_Nothing()
        {
            Scenario s = Arrange();
            zava_observation original = ZavaData.Observation(s.Site, zava_observation.zava_statusOptionSet.Triaged);
            s.Pipeline.Seed(original);

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), duplicateOfId: original.Id.ToString()));

            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, Saved(s, s.Observation.Id).zava_status);
            Assert.Empty(Actions(s));
            Assert.Empty(SharesOf(s.Pipeline, s.Observation.ToEntityReference()));
            Assert.Empty(SharesOf(s.Pipeline, original.ToEntityReference()));
        }

        [Theory]
        [Trait("Case", "OBS-001/C16")]
        [InlineData(0, "No owner team named 'Lyon plant team' exists. The corrective action of a triage is shared with the owner team of the observation's site: ask an administrator to create the owner team 'Lyon plant team' before confirming the triage.")]
        [InlineData(2, "Several owner teams are named 'Lyon plant team'. The corrective action of a triage is shared with exactly one owner team: ask an administrator to keep only one.")]
        public void Triage_Without_Exactly_One_Site_Owner_Team_Is_Refused_Before_Any_Write(int teams, string expected)
        {
            Scenario s = Arrange(siteOwnerTeams: teams);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString())));

            Assert.Equal(expected, ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-001/C16")]
        public void Duplicate_Does_Not_Need_A_Site_Owner_Team()
        {
            Scenario s = Arrange(siteOwnerTeams: 0);
            zava_observation original = ZavaData.Observation(s.Site, zava_observation.zava_statusOptionSet.Triaged);
            s.Pipeline.Seed(original);

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString(), duplicateOfId: original.Id.ToString()));

            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, Saved(s, s.Observation.Id).zava_status);
        }

        // OBS-001/C17, C18: the org's roles. The caller is the HSE lead of the site unless another caller is given.
        private static Scenario ArrangeSecured(ZavaOrg org, Guid lead, Guid? caller = null)
        {
            org.Lyon.zava_hselead = new EntityReference("systemuser", lead);
            zava_area area = ZavaData.Area(org.Lyon);
            zava_observation observation = org.Observation(org.Lyon);
            observation.zava_status = zava_observation.zava_statusOptionSet.New;
            observation.zava_severity = null;
            observation.zava_likelihood = null;
            observation.zava_area = area.ToEntityReference();
            observation.zava_equipment = zava_observation.zava_equipmentOptionSet.Press;
            PluginPipeline pipeline = org.Pipeline(caller ?? lead, out _)
                .Register<ConfirmTriagePlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(area, observation);
            return new Scenario { Pipeline = pipeline, HseLead = lead, Site = org.Lyon, Observation = observation, Area = area, SiteTeam = org.LyonTeam };
        }

        [Fact]
        [Trait("Case", "OBS-001/C17")]
        public void Triage_By_An_HSE_Coordinator_Creates_And_Shares_Under_The_Orgs_Roles()
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeSecured(org, org.LyonLead);

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString()));

            zava_correctiveaction action = Assert.Single(Actions(s));
            PrincipalAccess share = Assert.Single(SharesOf(s.Pipeline, action.ToEntityReference()));
            Assert.Equal(org.LyonTeam.Id, share.Principal.Id);
        }

        [Fact]
        [Trait("Case", "OBS-001/C17")]
        public void A_Failed_Share_Rolls_The_Triage_Back()
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeSecured(org, org.LyonLeadWithoutShare);

            Exception ex = Assert.ThrowsAny<Exception>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString())));

            Assert.Contains("prvSharezava_correctiveaction", ex.Message);
            AssertUntouched(s);
        }

        // OBS-001/C18 (known limit): Zava HSE Coordinator holds Create, Assign, Share, Read and Write on
        // corrective actions at business unit depth. A coordinator who is not the HSE lead triages fine when the lead is in their
        // business unit, and fails (rolled back) when the lead is in another one, as the Lyon HSE lead of the org's test
        // data is (root business unit). Recorded, not worked around.
        [Fact]
        [Trait("Case", "OBS-001/C18")]
        public void A_Coordinator_Triages_For_An_HSE_Lead_Of_Their_Business_Unit()
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeSecured(org, org.LyonLead, org.LyonCoordinator);

            s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString()));

            zava_correctiveaction action = Assert.Single(Actions(s));
            Assert.Equal(org.LyonLead, action.OwnerId.Id);
            Assert.Equal(org.LyonTeam.Id, Assert.Single(SharesOf(s.Pipeline, action.ToEntityReference())).Principal.Id);
        }

        [Fact]
        [Trait("Case", "OBS-001/C18")]
        public void A_Coordinator_Cannot_Triage_For_An_HSE_Lead_Of_Another_Business_Unit_And_Nothing_Is_Written()
        {
            var org = new ZavaOrg();
            Scenario s = ArrangeSecured(org, org.RootLead, org.LyonCoordinator);

            Exception ex = Assert.ThrowsAny<Exception>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString())));

            // Loose on purpose: the harness fails at the Create (prvCreatezava_correctiveaction); the live platform may name
            // Assign or Share instead. The rule holds either way: refused, nothing written.
            Assert.Contains("zava_correctiveaction", ex.Message);
            AssertUntouched(s);
        }

        private const string GoodPracticeRefusal = "A good practice is not triaged: close it once acknowledged.";

        [Fact]
        [Trait("Case", "OBS-006/C1")]
        public void A_Good_Practice_Is_Refused_For_Triage_Before_Any_Write()
        {
            Scenario s = Arrange(shape: o => o.zava_type = zava_observation.zava_typeOptionSet.Goodpractice);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(Request(s.Observation.Id.ToString())));

            Assert.Equal(GoodPracticeRefusal, ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }

        [Fact]
        [Trait("Case", "OBS-006/C2")]
        public void A_Good_Practice_Is_Refused_As_A_Duplicate_Too()
        {
            Scenario s = Arrange(shape: o => o.zava_type = zava_observation.zava_typeOptionSet.Goodpractice);
            zava_observation original = ZavaData.Observation(s.Site, zava_observation.zava_statusOptionSet.Triaged, 4, 3);
            s.Pipeline.Seed(original);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Execute(
                Request(s.Observation.Id.ToString(), duplicateOfId: original.Id.ToString())));

            Assert.Equal(GoodPracticeRefusal, ex.Message);
            AssertRejectTraced(s, ex);
            AssertUntouched(s);
        }
    }
}
