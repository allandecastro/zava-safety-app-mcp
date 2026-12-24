namespace Zava.Safety.Plugins.Tests.Services
{
    using System;
    using Microsoft.Xrm.Sdk;
    using Vela.Testing;
    using Xunit;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Plugins.Tests.Support;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>Unit tests of <see cref="SiteOwnerTeamService"/> (SITE-002) on a fake organization service.</summary>
    public sealed class SiteOwnerTeamServiceTests
    {
        private static InMemoryOrganizationService Org(params Entity[] rows)
        {
            var org = new InMemoryOrganizationService();
            org.Seed(rows);
            return org;
        }

        [Fact]
        [Trait("Case", "SITE-002/C1")]
        public void GetOwnerTeam_Returns_The_Owner_Team_Named_After_Each_Site()
        {
            zava_site lyon = ZavaData.NamedSite(ZavaData.Lyon);
            zava_site rotterdam = ZavaData.NamedSite(ZavaData.Rotterdam);
            Team lyonTeam = ZavaData.OwnerTeam(ZavaData.Lyon + " team");
            Team rotterdamTeam = ZavaData.OwnerTeam(ZavaData.Rotterdam + " team");
            var service = new SiteOwnerTeamService(Org(lyon, rotterdam, lyonTeam, rotterdamTeam));

            EntityReference forLyon = service.GetOwnerTeam(lyon.ToEntityReference());
            EntityReference forRotterdam = service.GetOwnerTeam(rotterdam.ToEntityReference());

            Assert.NotNull(forLyon);
            Assert.Equal(Team.EntityLogicalNameValue, forLyon.LogicalName);
            Assert.Equal(lyonTeam.Id, forLyon.Id);
            Assert.Equal(rotterdamTeam.Id, forRotterdam.Id);
        }

        [Fact]
        [Trait("Case", "SITE-002/C2")]
        public void GetOwnerTeam_Refuses_A_Site_Without_Owner_Team()
        {
            zava_site lyon = ZavaData.NamedSite(ZavaData.Lyon);
            var service = new SiteOwnerTeamService(Org(lyon, ZavaData.OwnerTeam(ZavaData.Rotterdam + " team")));

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => service.GetOwnerTeam(lyon.ToEntityReference()));

            Assert.Contains("'Zava Lyon team'", ex.Message);
        }

        [Fact]
        [Trait("Case", "SITE-002/C3")]
        public void GetOwnerTeam_Refuses_Two_Owner_Teams_With_The_Name()
        {
            zava_site lyon = ZavaData.NamedSite(ZavaData.Lyon);
            var service = new SiteOwnerTeamService(Org(
                lyon, ZavaData.OwnerTeam(ZavaData.Lyon + " team"), ZavaData.OwnerTeam(ZavaData.Lyon + " team")));

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => service.GetOwnerTeam(lyon.ToEntityReference()));

            Assert.Contains("'Zava Lyon team'", ex.Message);
            Assert.Contains("Several owner teams", ex.Message);
        }

        [Fact]
        [Trait("Case", "SITE-002/C4")]
        public void GetOwnerTeam_Ignores_An_Access_Team_With_The_Name()
        {
            zava_site lyon = ZavaData.NamedSite(ZavaData.Lyon);
            Team access = ZavaData.OwnerTeam(ZavaData.Lyon + " team");
            access.TeamType = Team.TeamTypeOptionSet.Access;
            var service = new SiteOwnerTeamService(Org(lyon, access));

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => service.GetOwnerTeam(lyon.ToEntityReference()));

            Assert.Contains("'Zava Lyon team'", ex.Message);
        }

        [Fact]
        [Trait("Case", "SITE-002/C5")]
        public void GetOwnerTeam_Refuses_A_Site_That_Does_Not_Exist()
        {
            var service = new SiteOwnerTeamService(Org(ZavaData.OwnerTeam(ZavaData.Lyon + " team")));
            var missing = new EntityReference(zava_site.EntityLogicalNameValue, Guid.NewGuid());

            var ex = Assert.Throws<InvalidPluginExecutionException>(() => service.GetOwnerTeam(missing));

            Assert.Contains(missing.Id.ToString(), ex.Message);
        }

        [Fact]
        [Trait("Case", "SITE-002/C6")]
        public void GetOwnerTeam_Takes_The_Exact_Name_Only()
        {
            zava_site lyon = ZavaData.NamedSite(ZavaData.Lyon);
            Team exact = ZavaData.OwnerTeam(ZavaData.Lyon + " team");
            var service = new SiteOwnerTeamService(Org(
                lyon, ZavaData.OwnerTeam(ZavaData.Lyon + " team 2"), ZavaData.OwnerTeam(ZavaData.Lyon), exact));

            EntityReference team = service.GetOwnerTeam(lyon.ToEntityReference());

            Assert.NotNull(team);
            Assert.Equal(exact.Id, team.Id);
        }

        [Fact]
        [Trait("Case", "SITE-002/C6")]
        public void GetOwnerTeam_Refuses_When_Only_Near_Names_Exist()
        {
            zava_site lyon = ZavaData.NamedSite(ZavaData.Lyon);
            var service = new SiteOwnerTeamService(Org(
                lyon, ZavaData.OwnerTeam(ZavaData.Lyon + " team 2"), ZavaData.OwnerTeam(ZavaData.Lyon)));

            Assert.Throws<InvalidPluginExecutionException>(() => service.GetOwnerTeam(lyon.ToEntityReference()));
        }
    }
}
