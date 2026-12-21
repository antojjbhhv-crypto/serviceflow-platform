using ServiceFlow.Application.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

public sealed class CustomerAccessPolicyTests
{
    [Fact]
    public void Dispatcher_with_membership_but_without_branch_access_is_denied()
    {
        var isCustomer = CustomerAccessPolicy.IsCustomerSelfService(
            allowCustomerMembership: true,
            hasStaffRole: true,
            hasCustomerRole: false,
            hasMembership: true);

        Assert.True(CustomerAccessPolicy.IsAuthorized(hasStaffRole: true, isCustomer));
        Assert.False(CustomerAccessPolicy.CanUseBranch(isCustomer, hasBranchAccess: false));
    }

    [Fact]
    public void Dispatcher_with_branch_access_is_allowed()
    {
        var isCustomer = CustomerAccessPolicy.IsCustomerSelfService(
            allowCustomerMembership: true,
            hasStaffRole: true,
            hasCustomerRole: false,
            hasMembership: true);

        Assert.True(CustomerAccessPolicy.CanUseBranch(isCustomer, hasBranchAccess: true));
    }

    [Fact]
    public void Customer_with_membership_skips_branch_access()
    {
        var isCustomer = CustomerAccessPolicy.IsCustomerSelfService(
            allowCustomerMembership: true,
            hasStaffRole: false,
            hasCustomerRole: true,
            hasMembership: true);

        Assert.True(CustomerAccessPolicy.IsAuthorized(hasStaffRole: false, isCustomer));
        Assert.True(CustomerAccessPolicy.CanUseBranch(isCustomer, hasBranchAccess: false));
    }

    [Fact]
    public void Customer_without_membership_is_denied()
    {
        var isCustomer = CustomerAccessPolicy.IsCustomerSelfService(
            allowCustomerMembership: true,
            hasStaffRole: false,
            hasCustomerRole: true,
            hasMembership: false);

        Assert.False(CustomerAccessPolicy.IsAuthorized(hasStaffRole: false, isCustomer));
        Assert.False(CustomerAccessPolicy.CanUseBranch(isCustomer, hasBranchAccess: false));
    }

    [Fact]
    public void Staff_with_Customer_role_still_needs_branch_access()
    {
        var isCustomer = CustomerAccessPolicy.IsCustomerSelfService(
            allowCustomerMembership: true,
            hasStaffRole: true,
            hasCustomerRole: true,
            hasMembership: true);

        Assert.False(isCustomer);
        Assert.True(CustomerAccessPolicy.IsAuthorized(hasStaffRole: true, isCustomer));
        Assert.False(CustomerAccessPolicy.CanUseBranch(isCustomer, hasBranchAccess: false));
    }
}
