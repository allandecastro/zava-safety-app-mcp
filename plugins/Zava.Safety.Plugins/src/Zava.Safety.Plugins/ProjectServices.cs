[assembly: Vela.DI.VelaServiceRegistrar(typeof(Zava.Safety.Plugins.ProjectServices))]

namespace Zava.Safety.Plugins
{
    using Microsoft.Xrm.Sdk;
    using Vela.Context;
    using Vela.DI;
    using Zava.Safety.Plugins.Services;

    /// <summary>
    /// The services shared by the whole assembly. The services and message sources registered here apply to every
    /// plugin and Custom API of this assembly, before each one's own <c>ConfigureServices</c> (which can still
    /// override them). Keep it stateless: the sandbox shares one instance across executions.
    /// </summary>
    public sealed class ProjectServices : IServiceRegistrar
    {
        /// <inheritdoc />
        public void Register(SimpleServiceResolver services, ILocalPluginContext context)
        {
            // Message texts: English only, constants in Zava.Safety.Shared.Messages.ProjectMessages (no localization
            // source to register).

            // The risk matrix rules (RMX-001, SITE-001), shared by ConfirmTriagePlugin and CorrectiveActionRulesPlugin.
            // Built on the caller's service: every read and write runs as the calling user.
            services.AddScoped<IRiskMatrixService>(r => new RiskMatrixService(r.GetRequiredService<IOrganizationService>()));

            // The same matrix read (RMX-001) as SYSTEM, for OBS-003 only (AnonymousObservationPlugin's risk-level steps), by
            // decision of the HSE lead (2026-12-23): a Zava Field Worker has no Read on zava_riskmatrix and keeps none,
            // yet their report gets the matrix level. Only the pair's level and due days come out.
            services.AddScoped<ISystemRiskMatrixReader>(r => new SystemRiskMatrixReader(context.SystemService));

            // The Read privilege check on corrective actions (CA-003 to CA-005), on the caller's service: asked before any
            // read, so a caller without it gets an answer instead of the platform's fault (zava-corrective-action-scope).
            services.AddScoped<ICorrectiveActionAccessService>(r => new CorrectiveActionAccessService(r.GetRequiredService<IOrganizationService>()));

            // The caller's corrective actions (CA-003 to CA-005: access, site supervisor scope, Open actions, counts), on
            // the caller's service: a user lists only what their security role and their teams' shares let them read.
            services.AddScoped<IMyCorrectiveActionsService>(r => new MyCorrectiveActionsService(
                r.GetRequiredService<IOrganizationService>(),
                r.GetRequiredService<ICorrectiveActionAccessService>()));

            // The owner team of a site (SITE-002), used by AnonymousObservationPlugin (OBS-002) and ConfirmTriagePlugin
            // (OBS-001, the team the new action is shared with). Built on SYSTEM by design
            // zava-anonymous-observation: the reporter (a field worker) may not read teams. Only the team reference comes
            // out; the share itself runs as the caller.
            services.AddScoped<ISiteOwnerTeamService>(r => new SiteOwnerTeamService(context.SystemService));
        }
    }
}
