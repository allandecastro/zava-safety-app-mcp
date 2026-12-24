namespace Zava.Safety.Plugins.Services
{
    using System;
    using Microsoft.Crm.Sdk.Messages;
    using Microsoft.Xrm.Sdk;

    /// <summary>
    /// Whether a user holds the Read privilege on corrective actions (CA-003, CA-004, CA-005), checked before any read of
    /// zava_correctiveaction so that a caller without it (e.g. Zava Field Worker) gets an answer, not the platform's
    /// privilege fault (a failed data operation ends the plug-in's transaction and cannot be caught and continued).
    /// </summary>
    public interface ICorrectiveActionAccessService
    {
        /// <summary>Whether <paramref name="userId"/> holds prvReadzava_correctiveaction, at any depth, from a role or a team role.</summary>
        /// <param name="userId">The systemuser id (the caller).</param>
        /// <returns>True when the user may read some corrective actions.</returns>
        bool CanReadCorrectiveActions(Guid userId);
    }

    /// <summary>Implements <see cref="ICorrectiveActionAccessService"/> with the service it is given (the caller's).</summary>
    public sealed class CorrectiveActionAccessService(IOrganizationService service) : ICorrectiveActionAccessService
    {
        /// <summary>The privilege name (case-sensitive) checked.</summary>
        public const string ReadPrivilegeName = "prvReadzava_correctiveaction";

        private readonly IOrganizationService _service = service;

        /// <inheritdoc />
        public bool CanReadCorrectiveActions(Guid userId)
        {
            // Includes the privileges inherited from team roles. A user without the privilege gets an empty list, not
            // a fault (checked read-only in the org on 2026-12-23).
            var response = (RetrieveUserPrivilegeByPrivilegeNameResponse)_service.Execute(new RetrieveUserPrivilegeByPrivilegeNameRequest
            {
                UserId = userId,
                PrivilegeName = ReadPrivilegeName,
            });
            return response.RolePrivileges != null && response.RolePrivileges.Length > 0;
        }
    }
}
