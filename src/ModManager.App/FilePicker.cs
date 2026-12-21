using Microsoft.Win32;

namespace ModManager.App;

/// <summary>The Windows open, save and folder pickers.</summary>
internal static class FilePicker
{
    /// <summary>The files picked, or none when cancelled.</summary>
    public static string[] Open(string title, string filter, bool multiselect = false)
    {
#if TEST_BUILD
        if (Views.SelfTest.Running)
            return Views.SelfTest.PickFiles(title);
#endif
        var dialog = new OpenFileDialog { Title = title, Filter = filter, Multiselect = multiselect };
        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }

    /// <summary>The path to save to, or null when cancelled.</summary>
    public static string? Save(string title, string fileName, string filter)
    {
#if TEST_BUILD
        if (Views.SelfTest.Running)
            return Views.SelfTest.PickSave(title, fileName);
#endif
        var dialog = new SaveFileDialog { Title = title, FileName = fileName, Filter = filter };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <summary>The folder picked, or null when cancelled.</summary>
    public static string? Folder(string title, string? initial)
    {
        var dialog = new OpenFolderDialog { Title = title, InitialDirectory = initial };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
