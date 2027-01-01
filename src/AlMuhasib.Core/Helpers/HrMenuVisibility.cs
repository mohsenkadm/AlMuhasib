namespace AlMuhasib.Core.Helpers;

/// <summary>قواعد ظهور قائمة الموارد البشرية حسب علم الميزة وموقع العنصر.</summary>
public static class HrMenuVisibility
{
    public const string PartnersGroupKey = "partners";
    public const string HrGroupKey = "hr";
    public const string EmployeesScreen = "Employees";
    public const string EmployeeStatementScreen = "EmployeeStatement";

    public static readonly string[] HrOnlyScreens =
    [
        "HrShifts",
        "HrAttendance",
        "HrLeaves",
        "HrAdjustments",
        "HrAdvanceSchedules",
        "HrPayroll",
        "HrReports"
    ];

    public static bool IsHrOnlyScreen(string? screenName) =>
        !string.IsNullOrWhiteSpace(screenName)
        && HrOnlyScreens.Contains(screenName, StringComparer.OrdinalIgnoreCase);

    public static bool IsEmployeeScreen(string? screenName) =>
        string.Equals(screenName, EmployeesScreen, StringComparison.OrdinalIgnoreCase)
        || string.Equals(screenName, EmployeeStatementScreen, StringComparison.OrdinalIgnoreCase);

    /// <summary>هل يظهر عنصر القائمة في مجموعته الحالية؟</summary>
    public static bool Allow(string? parentCategoryKey, string? screenName, bool hrEnabled)
    {
        if (IsHrOnlyScreen(screenName))
            return hrEnabled;

        if (!IsEmployeeScreen(screenName))
            return true;

        if (string.Equals(parentCategoryKey, HrGroupKey, StringComparison.OrdinalIgnoreCase))
            return hrEnabled;

        if (string.Equals(parentCategoryKey, PartnersGroupKey, StringComparison.OrdinalIgnoreCase))
            return !hrEnabled;

        return true;
    }

    public static bool ShowHrGroup(bool hrEnabled) => hrEnabled;

    /// <summary>
    /// أبناء كروبات الفلاوت تُحسب رؤيتهم مع الكروب. التمريرة الثانية على القائمة المسطّحة يجب تخطيها.
    /// </summary>
    public static bool SkipFlattenedChildVisibilityPass(bool isSubItem) => isSubItem;

    /// <summary>الرؤية النهائية بعد تمريرة الكروب ثم تمريرة القائمة المسطّحة.</summary>
    public static bool ResolveVisibleAfterMenuPasses(bool isSubItem, bool flyoutPassVisible, bool flattenedPassVisible) =>
        SkipFlattenedChildVisibilityPass(isSubItem) ? flyoutPassVisible : flattenedPassVisible;
}
