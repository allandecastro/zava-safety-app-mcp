namespace Zava.Safety.Plugins.Tests.Support
{
    using System;
    using System.Collections.Generic;
    using Zava.Safety.Plugins.Services;

    /// <summary>
    /// Test double of <see cref="ICorrectiveActionAccessService"/>: the harness does not model
    /// RetrieveUserPrivilegeByPrivilegeName. It answers what the scenario's roles say: every user can read corrective
    /// actions except the ones given as denied (a Zava Field Worker). The real service is tested on its own
    /// (CorrectiveActionAccessServiceTests).
    /// </summary>
    public sealed class CorrectiveActionAccessFake : ICorrectiveActionAccessService
    {
        private readonly HashSet<Guid> _denied;

        /// <summary>Initializes a new instance of the <see cref="CorrectiveActionAccessFake"/> class.</summary>
        /// <param name="denied">The users without the Read privilege on corrective actions.</param>
        public CorrectiveActionAccessFake(params Guid[] denied) => _denied = new HashSet<Guid>(denied);

        /// <summary>Gets the users asked about, in order.</summary>
        public List<Guid> Asked { get; } = new List<Guid>();

        /// <inheritdoc />
        public bool CanReadCorrectiveActions(Guid userId)
        {
            Asked.Add(userId);
            return !_denied.Contains(userId);
        }
    }
}
