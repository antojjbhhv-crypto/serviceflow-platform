namespace ServiceFlow.Application.Operations;

public static class CustomerAccessPolicy
{
    public static bool IsCustomerSelfService(
        bool allowCustomerMembership,
        bool hasStaffRole,
        bool hasCustomerRole,
        bool hasMembership) =>
        allowCustomerMembership && !hasStaffRole && hasCustomerRole && hasMembership;

    public static bool IsAuthorized(bool hasStaffRole, bool isCustomerSelfService) =>
        hasStaffRole || isCustomerSelfService;

    public static bool CanUseBranch(bool isCustomerSelfService, bool hasBranchAccess) =>
        isCustomerSelfService || hasBranchAccess;
}
