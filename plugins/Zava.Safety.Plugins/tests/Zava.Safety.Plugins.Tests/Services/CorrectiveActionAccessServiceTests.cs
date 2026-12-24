namespace Zava.Safety.Plugins.Tests.Services
{
    using System;
    using System.Collections.Generic;
    using Microsoft.Crm.Sdk.Messages;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Xunit;
    using Zava.Safety.Plugins.Services;

    /// <summary>
    /// Tests of <see cref="CorrectiveActionAccessService"/> (CA-003/C6, CA-004/C9, CA-005/C10): the harness does not model
    /// RetrieveUserPrivilegeByPrivilegeName, so a stub service answers it as the org does (checked read-only on
    /// 2026-12-23: an empty RolePrivileges, no fault, for a user without the privilege).
    /// </summary>
    public sealed class CorrectiveActionAccessServiceTests
    {
        private sealed class PrivilegeStub(params RolePrivilege[] answer) : IOrganizationService
        {
            public List<OrganizationRequest> Requests { get; } = new List<OrganizationRequest>();

            public OrganizationResponse Execute(OrganizationRequest request)
            {
                Requests.Add(request);
                var response = new RetrieveUserPrivilegeByPrivilegeNameResponse();
                response.Results["RolePrivileges"] = answer;
                return response;
            }

            public Guid Create(Entity entity) => throw new NotSupportedException();

            public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet) => throw new NotSupportedException();

            public void Update(Entity entity) => throw new NotSupportedException();

            public void Delete(string entityName, Guid id) => throw new NotSupportedException();

            public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => throw new NotSupportedException();

            public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => throw new NotSupportedException();

            public EntityCollection RetrieveMultiple(QueryBase query) => throw new NotSupportedException();
        }

        [Fact]
        [Trait("Case", "CA-003/C6")]
        public void Asks_For_The_Read_Privilege_Of_The_User_Once()
        {
            Guid user = Guid.NewGuid();
            var stub = new PrivilegeStub();

            new CorrectiveActionAccessService(stub).CanReadCorrectiveActions(user);

            var request = Assert.IsType<RetrieveUserPrivilegeByPrivilegeNameRequest>(Assert.Single(stub.Requests));
            Assert.Equal(user, request.UserId);
            Assert.Equal("prvReadzava_correctiveaction", request.PrivilegeName);
        }

        [Fact]
        [Trait("Case", "CA-003/C6")]
        public void No_Role_Privilege_Means_No_Read()
        {
            Assert.False(new CorrectiveActionAccessService(new PrivilegeStub()).CanReadCorrectiveActions(Guid.NewGuid()));
        }

        [Fact]
        [Trait("Case", "CA-003/C6")]
        public void A_Role_Privilege_At_Any_Depth_Means_Read()
        {
            var basic = new RolePrivilege { Depth = PrivilegeDepth.Basic, PrivilegeName = "prvReadzava_correctiveaction" };

            Assert.True(new CorrectiveActionAccessService(new PrivilegeStub(basic)).CanReadCorrectiveActions(Guid.NewGuid()));
        }
    }
}
