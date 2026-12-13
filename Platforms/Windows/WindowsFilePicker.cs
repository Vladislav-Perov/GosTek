/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Нативный диалог выбора файлов Windows (IFileOpenDialog) с точными фильтрами (.zip, .docx, *.*)
 * СОДЕРЖИМОЕ: WindowsFilePicker
 * ЗАВИСИМОСТИ: System.Runtime.InteropServices, Microsoft.Maui.Storage
 * ==============================================================================
 */
using System.Runtime.InteropServices;

namespace GosTek.Platforms.Windows;

internal static class WindowsFilePicker
{
    private static readonly Guid ClsidFileOpenDialog = new("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7");
    private const uint FosNoChangeDir = 0x8;
    private const uint FosForceFileSystem = 0x40;
    private const uint FosPathMustExist = 0x800;
    private const uint FosFileMustExist = 0x1000;
    private const uint SigdnFileSysPath = 0x80058000;
    private const int HrCancelled = unchecked((int)0x800704C7);

    internal static Task<(bool Handled, FileResult? File)> PickFileAsync(
        string title,
        IReadOnlyList<(string Name, string Pattern)> filters)
    {
        if (MainThread.IsMainThread)
            return Task.FromResult(PickOnUiThread(title, filters));

        return MainThread.InvokeOnMainThreadAsync(() => PickOnUiThread(title, filters));
    }

    internal static bool TryVerifyDialogConfiguration(
        string title,
        IReadOnlyList<(string Name, string Pattern)> filters,
        out uint appliedFilterIndex)
    {
        appliedFilterIndex = 0;
        INativeFileOpenDialog? dialog = null;
        try
        {
            dialog = CreateConfiguredDialog(title, filters);
            if (dialog is null)
                return false;

            if (filters.Count > 0)
                dialog.GetFileTypeIndex(out appliedFilterIndex);

            return true;
        }
        finally
        {
            if (dialog is not null && Marshal.IsComObject(dialog))
                Marshal.FinalReleaseComObject(dialog);
        }
    }

    private static INativeFileOpenDialog? CreateConfiguredDialog(
        string title,
        IReadOnlyList<(string Name, string Pattern)> filters)
    {
        var dialogType = Type.GetTypeFromCLSID(ClsidFileOpenDialog);
        if (dialogType is null)
            return null;

        if (Activator.CreateInstance(dialogType) is not INativeFileOpenDialog dialog)
            return null;

        dialog.GetOptions(out uint options);
        dialog.SetOptions(options | FosNoChangeDir | FosForceFileSystem | FosPathMustExist | FosFileMustExist);

        if (!string.IsNullOrWhiteSpace(title))
            dialog.SetTitle(title);

        if (filters.Count > 0)
        {
            var specs = new FilterSpec[filters.Count];
            for (int i = 0; i < filters.Count; i++)
            {
                specs[i] = new FilterSpec
                {
                    Name = filters[i].Name,
                    Pattern = filters[i].Pattern
                };
            }
            dialog.SetFileTypes((uint)specs.Length, specs);
            dialog.SetFileTypeIndex(1);
        }

        return dialog;
    }

    private static (bool Handled, FileResult? File) PickOnUiThread(
        string title,
        IReadOnlyList<(string Name, string Pattern)> filters)
    {
        INativeFileOpenDialog? dialog = null;
        INativeShellItem? resultItem = null;
        IntPtr pathPtr = IntPtr.Zero;

        try
        {
            dialog = CreateConfiguredDialog(title, filters);
            if (dialog is null)
                return (false, null);

            IntPtr owner = WindowSizing.GetActiveWindowHandle();
            int hr = dialog.Show(owner);
            if (hr == HrCancelled)
                return (true, null);

            if (hr < 0)
                Marshal.ThrowExceptionForHR(hr);

            dialog.GetResult(out resultItem);
            if (resultItem is null)
                return (true, null);

            resultItem.GetDisplayName(SigdnFileSysPath, out pathPtr);
            var selectedPath = Marshal.PtrToStringUni(pathPtr);
            if (string.IsNullOrWhiteSpace(selectedPath))
                return (true, null);

            return (true, new FileResult(selectedPath));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[WindowsFilePicker] Native dialog fallback: {ex.Message}");
            return (false, null);
        }
        finally
        {
            if (pathPtr != IntPtr.Zero)
                Marshal.FreeCoTaskMem(pathPtr);
            if (resultItem is not null && Marshal.IsComObject(resultItem))
                Marshal.FinalReleaseComObject(resultItem);
            if (dialog is not null && Marshal.IsComObject(dialog))
                Marshal.FinalReleaseComObject(dialog);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FilterSpec
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string Name;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string Pattern;
    }

    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface INativeShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out INativeShellItem? parent);
        void GetDisplayName(uint sigdnName, out IntPtr namePtr);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(INativeShellItem other, uint hint, out int order);
    }

    [ComImport]
    [Guid("d57c7288-d4ad-4768-be02-9d969532d960")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface INativeFileOpenDialog
    {
        [PreserveSig]
        int Show(IntPtr hwndOwner);
        void SetFileTypes(uint count, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] FilterSpec[] specs);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(INativeShellItem folder);
        void SetFolder(INativeShellItem folder);
        void GetFolder(out INativeShellItem? folder);
        void GetCurrentSelection(out INativeShellItem? item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string? name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void GetResult(out INativeShellItem? item);
        void AddPlace(INativeShellItem item, int alignment);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string ext);
        void Close(int hr);
        void SetClientGuid(ref Guid guid);
        void ClearClientData();
        void SetFilter(IntPtr filter);
        void GetResults(out IntPtr items);
        void GetSelectedItems(out IntPtr items);
    }
}
