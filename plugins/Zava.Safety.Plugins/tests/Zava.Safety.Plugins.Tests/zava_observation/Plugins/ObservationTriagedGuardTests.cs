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
    /// Acceptance tests of OBS-004, the Triaged guard step of <see cref="AnonymousObservationPlugin"/> (Update,
    /// PreOperation, Sync, pre-image), through <see cref="PluginPipeline"/>, and its interplay with zava_ConfirmTriage.
    /// </summary>
    public sealed class ObservationTriagedGuardTests
    {
        private const string AllMissing = "Severity, Likelihood, Area, Equipment, Type, Event date and time, Description";

        private sealed class Scenario
        {
            public PluginPipeline Pipeline { get; set; }

            public zava_site Site { get; set; }

            public zava_area Area { get; set; }
        }

        private static Scenario Arrange()
        {
            zava_site site = ZavaData.Site(Guid.NewGuid());
            zava_area area = ZavaData.Area(site);
            PluginPipeline pipeline = PluginPipeline.Empty()
                .Register<AnonymousObservationPlugin>()
                .Seed(ZavaData.Matrix())
                .Seed(site, area);
            return new Scenario { Pipeline = pipeline, Site = site, Area = area };
        }

        /// <summary>A New observation with every field a triage needs (S4 L3, area, equipment, type, date, description).</summary>
        private static zava_observation Complete(Scenario s, zava_observation.zava_statusOptionSet status = zava_observation.zava_statusOptionSet.New)
        {
            zava_observation observation = ZavaData.Observation(s.Site, status, 4, 3);
            observation.zava_risklevel = Zava_risklevel.High;
            observation.zava_area = s.Area.ToEntityReference();
            observation.zava_equipment = zava_observation.zava_equipmentOptionSet.Press;
            return observation;
        }

        /// <summary>A New observation as reported, without any of the fields a triage needs.</summary>
        private static zava_observation Bare(Scenario s)
        {
            zava_observation observation = ZavaData.Observation(s.Site);
            observation.zava_type = null;
            observation.zava_eventdatetime = null;
            observation.zava_description = null;
            return observation;
        }

        private static zava_observation Saved(Scenario s, Guid id) =>
            s.Pipeline.GetAll(zava_observation.EntityLogicalNameValue).Single(e => e.Id == id).ToEntity<zava_observation>();

        private static string Refusal(string missing) =>
            "An observation can be set to Triaged only with a severity, a likelihood, an area, an equipment, a type, an event date and time and a description. Missing: "
            + missing + ". Use Confirm triage.";

        private static InvalidPluginExecutionException Refused(Scenario s, zava_observation update)
        {
            var ex = Assert.Throws<InvalidPluginExecutionException>(() => s.Pipeline.Service.Update(update));
            Assert.Contains("ZAVA-REJECT " + ex.Message, s.Pipeline.Trace.Output);
            return ex;
        }

        private static zava_observation ToTriaged(Guid id) =>
            new zava_observation { Id = id, zava_status = zava_observation.zava_statusOptionSet.Triaged };

        [Fact]
        [Trait("Case", "OBS-004/C1")]
        public void Triaged_Without_Equipment_Is_Refused_Naming_It()
        {
            Scenario s = Arrange();
            zava_observation observation = Complete(s);
            observation.zava_equipment = null;
            s.Pipeline.Seed(observation);

            InvalidPluginExecutionException ex = Refused(s, ToTriaged(observation.Id));

            Assert.Equal(Refusal("Equipment"), ex.Message);
            Assert.Equal(zava_observation.zava_statusOptionSet.New, Saved(s, observation.Id).zava_status);
        }

        [Fact]
        [Trait("Case", "OBS-004/C2")]
        public void Triaged_On_A_Bare_Report_Is_Refused_Naming_Every_Missing_Field()
        {
            Scenario s = Arrange();
            zava_observation observation = Bare(s);
            s.Pipeline.Seed(observation);

            InvalidPluginExecutionException ex = Refused(s, ToTriaged(observation.Id));

            Assert.Equal(Refusal(AllMissing), ex.Message);
            Assert.Equal(zava_observation.zava_statusOptionSet.New, Saved(s, observation.Id).zava_status);
        }

        [Fact]
        [Trait("Case", "OBS-004/C3")]
        public void Triaged_With_Every_Field_Is_Saved_And_The_Step_Runs_On_Update_PreOperation()
        {
            Scenario s = Arrange();
            zava_observation observation = Complete(s);
            s.Pipeline.Seed(observation);

            s.Pipeline.Service.Update(ToTriaged(observation.Id));

            // OBS-004 and OBS-005's Closed guard (not Closed: nothing counted) both run on the status (amended 2026-12-24).
            Assert.Equal(2, s.Pipeline.ExecutionLog.Count);
            Assert.All(s.Pipeline.ExecutionLog, run =>
            {
                Assert.Equal("Update", run.Message);
                Assert.Equal(PluginStages.PreOperation, run.Stage);
                Assert.True(run.HandlerInvoked);
            });
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, Saved(s, observation.Id).zava_status);
        }

        [Fact]
        [Trait("Case", "OBS-004/C4")]
        public void The_Update_That_Sets_Triaged_May_Bring_The_Missing_Fields()
        {
            Scenario s = Arrange();
            zava_observation observation = Bare(s);
            s.Pipeline.Seed(observation);

            s.Pipeline.Service.Update(new zava_observation
            {
                Id = observation.Id,
                zava_status = zava_observation.zava_statusOptionSet.Triaged,
                zava_severity = 4,
                zava_likelihood = 3,
                zava_area = s.Area.ToEntityReference(),
                zava_equipment = zava_observation.zava_equipmentOptionSet.Crane,
                zava_type = zava_observation.zava_typeOptionSet.Nearmiss,
                zava_eventdatetime = new DateTime(2026, 12, 21, 8, 0, 0, DateTimeKind.Utc),
                zava_description = "A load swung over the walkway.",
            });

            zava_observation saved = Saved(s, observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, saved.zava_status);
            Assert.Equal(Zava_risklevel.High, saved.zava_risklevel);
        }

        [Theory]
        [Trait("Case", "OBS-004/C5")]
        [InlineData("zava_severity", "Severity")]
        [InlineData("zava_likelihood", "Likelihood")]
        [InlineData("zava_area", "Area")]
        [InlineData("zava_equipment", "Equipment")]
        [InlineData("zava_type", "Type")]
        [InlineData("zava_eventdatetime", "Event date and time")]
        [InlineData("zava_description", "Description")]
        public void Clearing_A_Field_Of_A_Triaged_Observation_Is_Refused(string column, string label)
        {
            Scenario s = Arrange();
            zava_observation observation = Complete(s, zava_observation.zava_statusOptionSet.Triaged);
            s.Pipeline.Seed(observation);
            var update = new zava_observation { Id = observation.Id };
            update[column] = null;

            InvalidPluginExecutionException ex = Refused(s, update);

            Assert.Equal(Refusal(label), ex.Message);
            Assert.NotNull(Saved(s, observation.Id)[column]);
        }

        [Theory]
        [Trait("Case", "OBS-004/C5")]
        [InlineData("")]
        [InlineData("   ")]
        public void A_Blank_Description_Counts_As_Missing(string description)
        {
            Scenario s = Arrange();
            zava_observation observation = Complete(s, zava_observation.zava_statusOptionSet.Triaged);
            s.Pipeline.Seed(observation);

            InvalidPluginExecutionException ex = Refused(s, new zava_observation { Id = observation.Id, zava_description = description });

            Assert.Equal(Refusal("Description"), ex.Message);
        }

        [Theory]
        [Trait("Case", "OBS-004/C6")]
        [InlineData(zava_observation.zava_statusOptionSet.Closed)]
        [InlineData(zava_observation.zava_statusOptionSet.Duplicate)]
        [InlineData(zava_observation.zava_statusOptionSet.New)]
        public void Other_Statuses_Are_Not_Checked(zava_observation.zava_statusOptionSet status)
        {
            Scenario s = Arrange();
            zava_observation observation = Bare(s);
            s.Pipeline.Seed(observation);

            s.Pipeline.Service.Update(new zava_observation { Id = observation.Id, zava_status = status, zava_severity = 2 });

            Assert.Equal(status, Saved(s, observation.Id).zava_status);
            Assert.Contains("is not Triaged", s.Pipeline.Trace.Output);
        }

        [Fact]
        [Trait("Case", "OBS-004/C6")]
        public void A_Triaged_Observation_Can_Be_Closed_Whatever_Its_Fields()
        {
            Scenario s = Arrange();
            zava_observation observation = Bare(s);
            observation.zava_status = zava_observation.zava_statusOptionSet.Triaged;
            s.Pipeline.Seed(observation);

            s.Pipeline.Service.Update(new zava_observation { Id = observation.Id, zava_status = zava_observation.zava_statusOptionSet.Closed });

            Assert.Equal(zava_observation.zava_statusOptionSet.Closed, Saved(s, observation.Id).zava_status);
        }

        // Intake stays lenient (by design): no step on Create, so a report is never refused for a
        // missing field, even one sent as Triaged (known limit, recorded in the rule).
        [Fact]
        [Trait("Case", "OBS-004/C7")]
        public void Create_Is_Not_Checked()
        {
            Scenario s = Arrange();

            Guid reported = s.Pipeline.Service.Create(new zava_observation { zava_name = "Wet floor", zava_site = s.Site.ToEntityReference() });
            Guid createdTriaged = s.Pipeline.Service.Create(new zava_observation
            {
                zava_name = "Imported",
                zava_site = s.Site.ToEntityReference(),
                zava_status = zava_observation.zava_statusOptionSet.Triaged,
            });

            Assert.Equal("Wet floor", Saved(s, reported).zava_name);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, Saved(s, createdTriaged).zava_status);
            Assert.DoesNotContain("ZAVA-REJECT", s.Pipeline.Trace.Output);
        }

        [Fact]
        [Trait("Case", "OBS-004/C8")]
        public void An_Update_Of_An_Unfiltered_Column_Does_Not_Fire()
        {
            Scenario s = Arrange();
            zava_observation observation = Bare(s);
            observation.zava_status = zava_observation.zava_statusOptionSet.Triaged;
            s.Pipeline.Seed(observation);

            s.Pipeline.Service.Update(new zava_observation { Id = observation.Id, zava_name = "Renamed", zava_justification = "Seen again." });

            Assert.Empty(s.Pipeline.ExecutionLog);
            Assert.Equal("Renamed", Saved(s, observation.Id).zava_name);
        }

        // Known limit: a Triaged observation saved before the rule without, say, an equipment keeps its other fields
        // locked until the missing ones come in the same save.
        [Fact]
        [Trait("Case", "OBS-004/C8")]
        public void An_Incomplete_Triaged_Observation_Is_Refused_On_Any_Checked_Change_Until_Completed()
        {
            Scenario s = Arrange();
            zava_observation observation = Complete(s, zava_observation.zava_statusOptionSet.Triaged);
            observation.zava_equipment = null;
            s.Pipeline.Seed(observation);

            InvalidPluginExecutionException ex = Refused(s, new zava_observation { Id = observation.Id, zava_severity = 5 });
            s.Pipeline.Service.Update(new zava_observation
            {
                Id = observation.Id,
                zava_severity = 5,
                zava_equipment = zava_observation.zava_equipmentOptionSet.Other,
            });

            Assert.Equal(Refusal("Equipment"), ex.Message);
            zava_observation saved = Saved(s, observation.Id);
            Assert.Equal(5, saved.zava_severity);
            Assert.Equal(zava_observation.zava_equipmentOptionSet.Other, saved.zava_equipment);
        }

        private static Scenario ArrangeWithConfirm(zava_observation observation, Scenario s)
        {
            s.Pipeline
                .Register<ConfirmTriagePlugin>()
                .Register<CorrectiveActionRulesPlugin>()
                .Seed(ZavaData.OwnerTeam(s.Site.zava_name + " team"))
                .Seed(observation);
            return s;
        }

        private static OrganizationRequest Confirm(Guid id, string areaId = null, string equipment = null, string duplicateOfId = null)
        {
            var request = new OrganizationRequest(ConfirmTriagePlugin.UniqueName);
            request[ConfirmTriagePlugin.ObservationIdParameter] = id.ToString();
            request[ConfirmTriagePlugin.SeverityParameter] = 4;
            request[ConfirmTriagePlugin.LikelihoodParameter] = 3;
            request[ConfirmTriagePlugin.ActionTitleParameter] = "Fix the oil leak";
            if (areaId != null)
            {
                request[ConfirmTriagePlugin.AreaIdParameter] = areaId;
            }

            if (equipment != null)
            {
                request[ConfirmTriagePlugin.EquipmentParameter] = equipment;
            }

            if (duplicateOfId != null)
            {
                request[ConfirmTriagePlugin.DuplicateOfIdParameter] = duplicateOfId;
            }

            return request;
        }

        [Fact]
        [Trait("Case", "OBS-004/C9")]
        public void Confirm_Triage_Passes_With_The_Equipment_Input()
        {
            Scenario s = Arrange();
            zava_observation observation = ZavaData.Observation(s.Site);
            observation.zava_area = s.Area.ToEntityReference();
            ArrangeWithConfirm(observation, s);

            OrganizationResponse response = s.Pipeline.Service.Execute(Confirm(observation.Id, equipment: "Ladder"));

            Assert.Equal("Triaged", response[ConfirmTriagePlugin.StatusProperty]);
            zava_observation saved = Saved(s, observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, saved.zava_status);
            Assert.Equal(zava_observation.zava_equipmentOptionSet.Ladder, saved.zava_equipment);
            Assert.DoesNotContain("ZAVA-REJECT", s.Pipeline.Trace.Output);
        }

        [Fact]
        [Trait("Case", "OBS-004/C9")]
        public void Confirm_Triage_Passes_With_The_AreaId_Input_And_The_Stored_Equipment()
        {
            Scenario s = Arrange();
            zava_observation observation = ZavaData.Observation(s.Site);
            observation.zava_equipment = zava_observation.zava_equipmentOptionSet.Forklift;
            ArrangeWithConfirm(observation, s);

            s.Pipeline.Service.Execute(Confirm(observation.Id, areaId: s.Area.Id.ToString()));

            zava_observation saved = Saved(s, observation.Id);
            Assert.Equal(zava_observation.zava_statusOptionSet.Triaged, saved.zava_status);
            Assert.Equal(s.Area.Id, saved.zava_area.Id);
        }

        [Fact]
        [Trait("Case", "OBS-004/C9")]
        public void Close_As_Duplicate_Passes_For_A_Bare_Observation()
        {
            Scenario s = Arrange();
            zava_observation observation = Bare(s);
            zava_observation original = Complete(s, zava_observation.zava_statusOptionSet.Triaged);
            s.Pipeline.Seed(original);
            ArrangeWithConfirm(observation, s);

            s.Pipeline.Service.Execute(Confirm(observation.Id, duplicateOfId: original.Id.ToString()));

            Assert.Equal(zava_observation.zava_statusOptionSet.Duplicate, Saved(s, observation.Id).zava_status);
        }
    }
}
