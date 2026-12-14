namespace WebUI.Common.Navigation;

public static class MenuNavigation
{
    public static string? Resolve(string controller, string action, string? mode = null)
    {
        if (controller.Equals("UserManager", StringComparison.OrdinalIgnoreCase) &&
            action.Equals("Index", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(mode, "password", StringComparison.OrdinalIgnoreCase))
            return "ChangePassword";

        return (controller.ToLowerInvariant(), action.ToLowerInvariant()) switch
        {
            ("baskoulvue", "index") => "BargeAnbar",
            ("bargebaskoul", "bargeanbar" or "bargeanbarlegacy") => "BargeAnbar",
            ("bargebaskoul", "listbargeanbar" or "editbargebaskoul") => "ListBargeAnbar",
            ("bargebaskoul", "uploadexcel") => "UploadExcel",
            ("apis", "syncserver") => "SyncServer",
            ("reports", "reportsetting") => "ReportSetting",
            ("weighbridgesite", "sitelist" or "createsite" or "editsite") => "SiteList",
            ("weighbridgesite", "selectsite") => "SelectSite",
            ("baskoullist", _) => "SiteList",
            ("basedata", _) => "DataList",
            ("windowsapis", "index") => "WindowsAPIs",
            ("changepassword", "index") => "ChangePassword",
            ("usermanager", "index" or "insert" or "edit" or "resetuserpassword" or "getaccess") => "UserManager",
            ("weighbridgeorganization", "codeurllist" or "inserturlmarkaz" or "edit") => "CodeURLList",
            _ => null
        };
    }

    public static string? Group(string? key) => key switch
    {
        "BargeAnbar" or "ListBargeAnbar" => "عملیات باسکول",
        "SiteList" or "DataList" or "ReportSetting" => "اطلاعات پایه و تنظیمات",
        "SyncServer" or "WindowsAPIs" => "ارتباطات",
        "UserManager" or "CodeURLList" => "مدیریت سامانه",
        "ChangePassword" => "حساب کاربری",
        _ => null
    };
}
