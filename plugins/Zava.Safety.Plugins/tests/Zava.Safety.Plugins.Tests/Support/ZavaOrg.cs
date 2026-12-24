namespace Zava.Safety.Plugins.Tests.Support
{
    using System;
    using System.Linq;
    using Microsoft.Xrm.Sdk;
    using Vela.Testing;
    using Vela.Testing.Security;
    using Zava.Safety.Plugins.Services;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// The security shape of the org for zava-corrective-action-scope (CA-003 to CA-005, OBS-001/C17), with the
    /// generated roles (Roles.cs): business units root, Lyon and Rotterdam; the owner teams "Zava Lyon team" and
    /// "Zava Rotterdam team" in their site business unit, holding Zava Site Supervisor; and the users below. The
    /// observations are owned by their site team in the site business unit, as in the org.
    /// </summary>
    public sealed class ZavaOrg
    {
        /// <summary>
        /// A test-only role: on Dataverse, environmentvariablevalue has no privilege of its own (its access follows the
        /// definition), while the harness asks for prvReadenvironmentvariablevalue. Every user gets it.
        /// </summary>
        public const string EnvironmentVariableValuesRole = "Test: environment variable values follow their definition";

        /// <summary>A test-only role: Zava HSE Coordinator without the Share privilege on corrective actions (OBS-001/C17).</summary>
        public const string CoordinatorWithoutShareRole = "Test: Zava HSE Coordinator without Share on corrective actions";

        /// <summary>Gets the root business unit ("Zava").</summary>
        public Guid RootBu { get; } = Guid.NewGuid();

        /// <summary>Gets the Lyon business unit.</summary>
        public Guid LyonBu { get; } = Guid.NewGuid();

        /// <summary>Gets the Rotterdam business unit.</summary>
        public Guid RotterdamBu { get; } = Guid.NewGuid();

        /// <summary>Gets a Zava Field Worker (Basic User + Zava Field Worker) of Rotterdam.</summary>
        public Guid FieldWorker { get; } = Guid.NewGuid();

        /// <summary>Gets a site supervisor of Lyon: Basic User, member of "Zava Lyon team".</summary>
        public Guid LyonSupervisor { get; } = Guid.NewGuid();

        /// <summary>Gets a site supervisor of Rotterdam: Basic User, member of "Zava Rotterdam team".</summary>
        public Guid RotterdamSupervisor { get; } = Guid.NewGuid();

        /// <summary>Gets the Lyon HSE lead: Basic User + Zava HSE Coordinator, in the Lyon business unit.</summary>
        public Guid LyonLead { get; } = Guid.NewGuid();

        /// <summary>Gets the Rotterdam HSE lead: Basic User + Zava HSE Coordinator, in the Rotterdam business unit.</summary>
        public Guid RotterdamLead { get; } = Guid.NewGuid();

        /// <summary>Gets another Zava HSE Coordinator of the Lyon business unit, member of no site team.</summary>
        public Guid LyonCoordinator { get; } = Guid.NewGuid();

        /// <summary>Gets a Lyon user with Basic User and the HSE Coordinator role without Share on corrective actions.</summary>
        public Guid LyonLeadWithoutShare { get; } = Guid.NewGuid();

        /// <summary>Gets an HSE lead in the root business unit (as the Lyon HSE lead of the org's test data).</summary>
        public Guid RootLead { get; } = Guid.NewGuid();

        /// <summary>Gets the Lyon site.</summary>
        public zava_site Lyon { get; } = ZavaData.NamedSite(ZavaData.Lyon);

        /// <summary>Gets the Rotterdam site.</summary>
        public zava_site Rotterdam { get; } = ZavaData.NamedSite(ZavaData.Rotterdam);

        /// <summary>Gets the owner team "Zava Lyon team".</summary>
        public Team LyonTeam { get; } = ZavaData.OwnerTeam(ZavaData.Lyon + " team");

        /// <summary>Gets the owner team "Zava Rotterdam team".</summary>
        public Team RotterdamTeam { get; } = ZavaData.OwnerTeam(ZavaData.Rotterdam + " team");

        /// <summary>
        /// A pipeline running as <paramref name="caller"/> with security enforced, the sites and teams seeded, and the
        /// access check answering as the roles do (only the Field Worker cannot read corrective actions).
        /// </summary>
        /// <param name="caller">The calling user.</param>
        /// <param name="access">The access check the plug-ins get.</param>
        /// <returns>The pipeline.</returns>
        public PluginPipeline Pipeline(Guid caller, out CorrectiveActionAccessFake access)
        {
            access = new CorrectiveActionAccessFake(FieldWorker);
            return PluginPipeline.Empty()
                .WithCurrentUser(caller)
                .WithSecurity(Configure)
                .WithService<ICorrectiveActionAccessService>(access)
                .Seed(Lyon, Rotterdam, LyonTeam, RotterdamTeam);
        }

        /// <summary>An observation of <paramref name="site"/>, Triaged S4 L3, owned by its site team in the site business unit.</summary>
        /// <param name="site">Lyon or Rotterdam.</param>
        /// <returns>The observation (not seeded).</returns>
        public zava_observation Observation(zava_site site)
        {
            bool lyon = site.Id == Lyon.Id;
            zava_observation observation = ZavaData.Observation(site, zava_observation.zava_statusOptionSet.Triaged, 4, 3);
            observation.OwnerId = (lyon ? LyonTeam : RotterdamTeam).ToEntityReference();
            observation["owningbusinessunit"] = new EntityReference("businessunit", lyon ? LyonBu : RotterdamBu);
            return observation;
        }

        /// <summary>An Open corrective action of <paramref name="observation"/> owned by <paramref name="owner"/> in <paramref name="businessUnit"/>.</summary>
        /// <param name="observation">Its observation.</param>
        /// <param name="owner">The owning user.</param>
        /// <param name="businessUnit">The owning business unit (the owner's).</param>
        /// <param name="dueInDays">Due date relative to today, or null.</param>
        /// <param name="name">Its name.</param>
        /// <returns>The action (not seeded).</returns>
        public zava_correctiveaction Action(zava_observation observation, Guid owner, Guid businessUnit, int? dueInDays, string name)
        {
            zava_correctiveaction action = ZavaData.CorrectiveAction(observation, owner, dueInDays, name, riskLevel: Zava_risklevel.High);
            action["owningbusinessunit"] = new EntityReference("businessunit", businessUnit);
            return action;
        }

        /// <summary>The org's roles, business units, teams and users, as Vela.Testing security configuration.</summary>
        /// <param name="s">The configuration.</param>
        public void Configure(SecurityConfiguration s) => s
            .BusinessUnit(RootBu, Guid.Empty)
            .BusinessUnit(LyonBu, RootBu)
            .BusinessUnit(RotterdamBu, RootBu)
            .Role(Roles.BasicUserName, Roles.BasicUserId, Roles.BasicUserTemplateId, Roles.BasicUser)
            .Role(Roles.ZavaFieldWorkerName, Roles.ZavaFieldWorkerId, Roles.ZavaFieldWorker)
            .Role(Roles.ZavaSiteSupervisorName, Roles.ZavaSiteSupervisorId, Roles.ZavaSiteSupervisor)
            .Role(Roles.ZavaHSECoordinatorName, Roles.ZavaHSECoordinatorId, Roles.ZavaHSECoordinator)
            .Role(EnvironmentVariableValuesRole, r => r.Grant("environmentvariablevalue", AccessLevel.Organization, Privilege.Read))
            .Role(CoordinatorWithoutShareRole, Guid.NewGuid(), Without(Roles.ZavaHSECoordinator, "zava_correctiveaction", "Share"))
            .User(LyonLeadWithoutShare, LyonBu, Roles.BasicUserName, CoordinatorWithoutShareRole, EnvironmentVariableValuesRole)
            .User(FieldWorker, RotterdamBu, Roles.BasicUserName, Roles.ZavaFieldWorkerName, EnvironmentVariableValuesRole)
            .User(LyonSupervisor, LyonBu, Roles.BasicUserName, EnvironmentVariableValuesRole)
            .User(RotterdamSupervisor, RotterdamBu, Roles.BasicUserName, EnvironmentVariableValuesRole)
            .User(LyonLead, LyonBu, Roles.BasicUserName, Roles.ZavaHSECoordinatorName, EnvironmentVariableValuesRole)
            .User(RotterdamLead, RotterdamBu, Roles.BasicUserName, Roles.ZavaHSECoordinatorName, EnvironmentVariableValuesRole)
            .User(LyonCoordinator, LyonBu, Roles.BasicUserName, Roles.ZavaHSECoordinatorName, EnvironmentVariableValuesRole)
            .User(RootLead, RootBu, Roles.BasicUserName, Roles.ZavaHSECoordinatorName, EnvironmentVariableValuesRole)
            .Team(LyonTeam.Id, LyonBu, Roles.ZavaSiteSupervisorName)
            .Team(RotterdamTeam.Id, RotterdamBu, Roles.ZavaSiteSupervisorName)
            .Member(LyonSupervisor, LyonTeam.Id)
            .Member(RotterdamSupervisor, RotterdamTeam.Id);

        /// <summary>The grants of a role without one (entity, privilege) pair, for a negative scenario.</summary>
        /// <param name="grants">The generated grants.</param>
        /// <param name="entity">The table.</param>
        /// <param name="privilege">The privilege to drop.</param>
        /// <returns>The other grants.</returns>
        public static (string Entity, string Level, string Privilege)[] Without(
            (string Entity, string Level, string Privilege)[] grants, string entity, string privilege) =>
            grants.Where(g => !(g.Entity == entity && g.Privilege == privilege)).ToArray();
    }
}
