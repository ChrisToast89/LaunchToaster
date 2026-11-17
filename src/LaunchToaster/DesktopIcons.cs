using System;
using System.Runtime.InteropServices;

namespace LaunchToaster;

/// <summary>
/// Windows' own "Show desktop icons" setting (right-click the desktop > View). Read and changed
/// through the desktop's folder view, as Explorer's menu does, so it sticks and either place can
/// undo it. Falls back to the menu's command message if the folder view won't take the change.
/// </summary>
static class DesktopIcons
{
    const uint FWF_NOICONS = 0x1000;

    /// <summary>Whether desktop icons are showing; null when the desktop can't be reached (Explorer not running).</summary>
    public static bool? Visible()
    {
        try
        {
            if (DesktopView() is { } view)
            {
                try { if (view.GetCurrentFolderFlags(out var flags) == 0) return (flags & FWF_NOICONS) == 0; }
                finally { Marshal.ReleaseComObject(view); }
            }
        }
        catch (Exception) { }
        return Native.DesktopIconsVisible();
    }

    /// <summary>Shows or hides desktop icons. True when Windows actually made the change.</summary>
    public static bool Set(bool show)
    {
        if (Visible() == show) return true;
        try
        {
            if (DesktopView() is { } view)
            {
                try
                {
                    if (view.GetCurrentFolderFlags(out var flags) == 0)
                        view.SetCurrentFolderFlags(FWF_NOICONS, show ? flags & ~FWF_NOICONS : flags | FWF_NOICONS);
                }
                finally { Marshal.ReleaseComObject(view); }
            }
        }
        catch (Exception) { }
        if (Visible() == show) return true;
        Native.ToggleDesktopIcons();
        return Visible() == show;
    }

    /// <summary>The desktop's folder view, found the documented way: ShellWindows → the desktop's browser → its active view.</summary>
    static IFolderView2? DesktopView()
    {
        var type = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"));   // CLSID_ShellWindows
        if (type == null || Activator.CreateInstance(type) is not IShellWindows windows) return null;
        try
        {
            object location = 0 /* CSIDL_DESKTOP */, root = null!;
            if (windows.FindWindowSW(ref location, ref root, 8 /* SWC_DESKTOP */, out _, 1 /* SWFO_NEEDDISPATCH */, out var dispatch) != 0
                || dispatch is not IServiceProvider services)
                return null;
            var sid = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");   // SID_STopLevelBrowser
            var iid = typeof(IShellBrowser).GUID;
            if (services.QueryService(ref sid, ref iid, out var browser) != 0 || browser is not IShellBrowser shell) return null;
            return shell.QueryActiveShellView(out var view) == 0 ? view as IFolderView2 : null;
        }
        finally { Marshal.ReleaseComObject(windows); }
    }

    /// <summary>IShellWindows through its vtable (it's a dual interface; the first four slots are IDispatch's).</summary>
    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellWindows
    {
        void GetTypeInfoCount(); void GetTypeInfo(); void GetIDsOfNames(); void Invoke();
        void get_Count(); void Item(); void _NewEnum();
        void Register(); void RegisterPending(); void Revoke(); void OnNavigate(); void OnActivated();
        [PreserveSig]
        int FindWindowSW(ref object loc, ref object locRoot, int swClass, out int hwnd, int options, [MarshalAs(UnmanagedType.IDispatch)] out object dispatch);
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser
    {
        void GetWindow(); void ContextSensitiveHelp(); void InsertMenusSB(); void SetMenuSB(); void RemoveMenusSB();
        void SetStatusTextSB(); void EnableModelessSB(); void TranslateAcceleratorSB(); void BrowseObject();
        void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
        [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }

    [ComImport, Guid("1af3a467-214f-4298-908e-06b03e0b39f9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView2
    {
        // IFolderView
        void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder(); void Item(); void ItemCount(); void Items();
        void GetSelectionMarkedItem(); void GetFocusedItem(); void GetItemPosition(); void GetSpacing(); void GetDefaultSpacing();
        void GetAutoArrange(); void SelectItem(); void SelectAndPositionItems();
        // IFolderView2
        void SetGroupBy(); void GetGroupBy(); void SetViewProperty(); void GetViewProperty(); void SetTileViewProperties();
        void SetExtendedTileViewProperties(); void SetText();
        [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags);
        [PreserveSig] int GetCurrentFolderFlags(out uint flags);
    }
}
