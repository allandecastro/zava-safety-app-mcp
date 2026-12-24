namespace Zava.Safety.Plugins
{
    using System;
    using System.Globalization;
    using Microsoft.Xrm.Sdk;
    using Vela.Context;
    using Zava.Safety.Shared.Messages;

    /// <summary>
    /// The one way the Zava Safety plug-ins refuse an operation (OBS-001, CA-001, CA-002, CA-005, RMX-001, SITE-001): a
    /// user-readable <see cref="InvalidPluginExecutionException"/>, traced with the "ZAVA-REJECT" prefix before it
    /// leaves the plug-in.
    /// </summary>
    public static class Rejections
    {
        /// <summary>The prefix of every rejection trace line.</summary>
        public const string TracePrefix = "ZAVA-REJECT";

        /// <summary>Builds the exception of a refusal from a <c>ProjectMessages</c> template.</summary>
        /// <param name="template">The message template.</param>
        /// <param name="args">The template arguments.</param>
        /// <returns>The exception to throw.</returns>
        public static InvalidPluginExecutionException Refuse(string template, params object[] args) =>
            new InvalidPluginExecutionException(string.Format(CultureInfo.InvariantCulture, template, args));

        /// <summary>Parses a Custom API input that must be a GUID (OBS-001, CA-005), or refuses it with ProjectMessages.NotAGuid.</summary>
        /// <param name="value">The input value (surrounding spaces are ignored).</param>
        /// <param name="parameter">The parameter name, for the message.</param>
        /// <returns>The GUID.</returns>
        /// <exception cref="InvalidPluginExecutionException">The value is not a GUID.</exception>
        public static Guid ParseGuid(string value, string parameter) =>
            Guid.TryParse(value?.Trim(), out Guid id) ? id : throw Refuse(ProjectMessages.NotAGuid, parameter, value);

        /// <summary>Writes the "ZAVA-REJECT &lt;reason&gt;" trace line of a refusal.</summary>
        /// <param name="ctx">The executing plug-in context (its tracing service).</param>
        /// <param name="rejection">The refusal about to leave the plug-in.</param>
        public static void Trace(ILocalPluginContext ctx, InvalidPluginExecutionException rejection) =>
            ctx.Trace("{0} {1}", TracePrefix, rejection.Message);
    }
}
