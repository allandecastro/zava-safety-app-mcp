namespace Zava.Safety.Plugins.Tests.Services
{
    using System;
    using Microsoft.Xrm.Sdk;
    using Vela.Testing;
    using Xunit;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>Unit tests of <see cref="RiskMatrixService"/> (RMX-001, SITE-001) on a fake organization service.</summary>
    public sealed class RiskMatrixServiceTests
    {
        private static (RiskMatrixService Service, InMemoryOrganizationService Org) Create()
        {
            var org = new InMemoryOrganizationService();
            org.Seed(ZavaData.Matrix());
            return (new RiskMatrixService(org), org);
        }

        [Fact]
        [Trait("Case", "RMX-001/C1")]
        public void GetRisk_Returns_The_Level_And_Due_Days_Of_The_Pair()
        {
            RiskResult risk = Create().Service.GetRisk(4, 3);

            Assert.NotNull(risk);
            Assert.Equal(Zava_risklevel.High, risk.Level);
            Assert.Equal(14, risk.DueDays);
        }

        [Theory]
        [Trait("Case", "RMX-001/C1")]
        [InlineData(1, 1)]
        [InlineData(3, 3)]
        [InlineData(5, 5)]
        [InlineData(5, 1)]
        public void GetRisk_Reads_The_Row_Of_Each_Pair(int severity, int likelihood)
        {
            RiskResult risk = Create().Service.GetRisk(severity, likelihood);

            Assert.NotNull(risk);
            Assert.Equal(ZavaData.Expected(severity, likelihood).Level, risk.Level);
            Assert.Equal(ZavaData.Expected(severity, likelihood).DueDays, risk.DueDays);
        }

        [Theory]
        [Trait("Case", "RMX-001/C2")]
        [InlineData(0)]
        [InlineData(6)]
        [InlineData(-1)]
        public void GetRisk_Rejects_A_Severity_Outside_1_To_5(int severity)
        {
            var ex = Assert.Throws<InvalidPluginExecutionException>(() => Create().Service.GetRisk(severity, 3));

            Assert.Contains("Severity must be between 1 and 5", ex.Message);
        }

        [Theory]
        [Trait("Case", "RMX-001/C3")]
        [InlineData(0)]
        [InlineData(6)]
        public void GetRisk_Rejects_A_Likelihood_Outside_1_To_5(int likelihood)
        {
            var ex = Assert.Throws<InvalidPluginExecutionException>(() => Create().Service.GetRisk(3, likelihood));

            Assert.Contains("Likelihood must be between 1 and 5", ex.Message);
        }

        [Fact]
        [Trait("Case", "RMX-001/C4")]
        public void GetRisk_Rejects_A_Pair_Without_Matrix_Row()
        {
            var ex = Assert.Throws<InvalidPluginExecutionException>(
                () => Create().Service.GetRisk(ZavaData.MissingSeverity, ZavaData.MissingLikelihood));

            Assert.Contains("No risk matrix row exists for severity 2 and likelihood 2", ex.Message);
        }

        [Fact]
        [Trait("Case", "SITE-001/C1")]
        public void GetSiteHseLead_Returns_The_HSE_Lead_Of_The_Observation_Site()
        {
            (RiskMatrixService service, InMemoryOrganizationService org) = Create();
            Guid lead = Guid.NewGuid();
            zava_site site = ZavaData.Site(lead);
            zava_observation observation = ZavaData.Observation(site);
            org.Seed(site, observation);

            EntityReference result = service.GetSiteHseLead(observation.Id);

            Assert.NotNull(result);
            Assert.Equal("systemuser", result.LogicalName);
            Assert.Equal(lead, result.Id);
        }

        [Fact]
        [Trait("Case", "SITE-001/C2")]
        public void GetSiteHseLead_Rejects_An_Unknown_Observation()
        {
            Guid unknown = Guid.NewGuid();

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => Create().Service.GetSiteHseLead(unknown));

            Assert.Contains($"Observation {unknown} does not exist", ex.Message);
        }

        [Fact]
        [Trait("Case", "SITE-001/C3")]
        public void GetSiteHseLead_Rejects_An_Observation_Without_Site()
        {
            (RiskMatrixService service, InMemoryOrganizationService org) = Create();
            zava_observation observation = ZavaData.Observation(site: null);
            org.Seed(observation);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => service.GetSiteHseLead(observation.Id));

            Assert.Contains("has no site", ex.Message);
        }

        [Fact]
        [Trait("Case", "SITE-001/C4")]
        public void GetSiteHseLead_Rejects_A_Site_Without_HSE_Lead()
        {
            (RiskMatrixService service, InMemoryOrganizationService org) = Create();
            zava_site site = ZavaData.Site(hseLead: null);
            zava_observation observation = ZavaData.Observation(site);
            org.Seed(site, observation);

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => service.GetSiteHseLead(observation.Id));

            Assert.Contains("has no HSE lead", ex.Message);
        }
    }
}
