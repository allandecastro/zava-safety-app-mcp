namespace Zava.Safety.Plugins.Tests.Support
{
    using Vela.Plugin;
    using Zava.Safety.Shared.Models.Generated;

    /// <summary>
    /// Test-only step (never packaged): it runs on every Update of a zava_observation owner, so a test sees in
    /// <c>PluginPipeline.ExecutionLog</c> whether a second write happened after the create (OBS-002/C3, C5).
    /// </summary>
    public sealed partial class ObservationOwnerWriteSpy(string unsecureConfig, string secureConfig) : EntityPluginBase<zava_observation>(unsecureConfig, secureConfig)
    {
        /// <inheritdoc />
        protected override void RegisterPluginSteps()
        {
            RegisterStep().OnUpdate()
                .PostOperation()
                .Sync()
                .FilterOn(e => e.OwnerId)
                .WithDescription("Test spy: records an owner write on zava_observation.")
                .Handle(OnObservationOwnerWritten);
        }

        private void OnObservationOwnerWritten(OnObservationOwnerWrittenContext ctx) =>
            ctx.Trace("Spy: owner of {0} written.", ctx.PrimaryEntityId);
    }
}
