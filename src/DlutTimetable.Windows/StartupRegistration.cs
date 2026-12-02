using System.IO;
using DlutTimetable.Application;
using DlutTimetable.Contracts;
using Microsoft.Win32;

namespace DlutTimetable.Windows;

public sealed class StartupRegistration : IStartupRegistration
{
    public const string ValueName="DlutDesktopTimetable";
    private const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    private readonly string keyPath;
    private readonly string valueName;
    public StartupRegistration():this(RunKey){}
    internal StartupRegistration(string keyPath,string valueName=ValueName)=>(this.keyPath,this.valueName)=(keyPath,valueName);
    public static StartupRegistration ForPortable(string dataDirectory)=>new(RunKey,PortableValueName(dataDirectory));
    internal static string PortableValueName(string dataDirectory)=>ValueName+".Portable."+
        (AuthProfileLocation.ScopeForDataDirectory(dataDirectory)??throw new ArgumentException("便携版启动项需要独立数据目录。"));
    public static bool IsPortableDataDirectory(string executable,string dataDirectory)
    {
        var app=Path.GetDirectoryName(executable);
        if(!string.Equals(Path.GetFileName(app),"app",StringComparison.OrdinalIgnoreCase) ||
           Path.GetDirectoryName(app) is not {} bundle || !File.Exists(Path.Combine(bundle,"Timetable.exe")))return false;
        return string.Equals(Path.Combine(bundle,"data"),Path.TrimEndingDirectorySeparator(dataDirectory),StringComparison.OrdinalIgnoreCase);
    }
    public string? Read()
    {
        using var key=Registry.CurrentUser.OpenSubKey(keyPath);
        if(key?.GetValue(valueName,null,RegistryValueOptions.DoNotExpandEnvironmentNames) is not { } value)return null;
        if(key.GetValueKind(valueName)!=RegistryValueKind.String || value is not string text)
            throw new InvalidDataException("应用启动项不是预期的字符串，未覆盖原值。");
        return text;
    }
    public void Write(string? command)
    {
        if(command is null)
        { using var key=Registry.CurrentUser.OpenSubKey(keyPath,writable:true);key?.DeleteValue(valueName,throwOnMissingValue:false); }
        else
        { using var key=Registry.CurrentUser.CreateSubKey(keyPath,writable:true);key.SetValue(valueName,command,RegistryValueKind.String); }
    }
    public static string CommandFor(string executable,string? dataDirectory=null)
    {
        if(!Path.IsPathFullyQualified(executable) || executable.IndexOfAny(['"','\r','\n','\0'])>=0
            || !string.Equals(Path.GetFileName(executable),"DlutTimetable.Desktop.exe",StringComparison.OrdinalIgnoreCase)
            || !File.Exists(executable))throw new ArgumentException("找不到有效的课表程序 EXE。");
        var command="\""+Path.GetFullPath(executable)+"\" --background";
        if(dataDirectory is not null)
        {
            if(!Path.IsPathFullyQualified(dataDirectory) || dataDirectory.IndexOfAny(['"','\r','\n','\0'])>=0 ||
               !IsPortableDataDirectory(executable,Path.GetFullPath(dataDirectory)))
                throw new ArgumentException("找不到与便携版相邻的数据目录。");
            command+=" --data-directory \""+Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory))+"\"";
        }
        if(command.Length>260)throw new ArgumentException("程序路径超过 Windows 登录启动项长度限制。");
        return command;
    }
}
