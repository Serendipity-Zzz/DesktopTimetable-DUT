#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <strsafe.h>
#include <wchar.h>

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE previous, PWSTR arguments, int show)
{
    static WCHAR directory[32768], executable[32768], command[32768], dataDirectory[32768];
    STARTUPINFOW startup = {0};
    PROCESS_INFORMATION process;
    DWORD length = GetModuleFileNameW(NULL, directory, ARRAYSIZE(directory));
    WCHAR *separator = length > 0 && length < ARRAYSIZE(directory) ? wcsrchr(directory, L'\\') : NULL;
    UNREFERENCED_PARAMETER(instance);
    UNREFERENCED_PARAMETER(previous);
    UNREFERENCED_PARAMETER(show);

    if (separator != NULL) {
        *separator = L'\0';
        BOOL useLocalData = FALSE;
        if (*arguments == L'\0' &&
            SUCCEEDED(StringCchPrintfW(dataDirectory, ARRAYSIZE(dataDirectory), L"%s\\data", directory))) {
            DWORD attributes = GetFileAttributesW(dataDirectory);
            useLocalData = attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY);
        }
        if (SUCCEEDED(StringCchCatW(directory, ARRAYSIZE(directory), L"\\app")) &&
            SUCCEEDED(StringCchPrintfW(executable, ARRAYSIZE(executable),
                                      L"%s\\DlutTimetable.Desktop.exe", directory)) &&
            SUCCEEDED(StringCchPrintfW(command, ARRAYSIZE(command),
                                      useLocalData ? L"\"%s\" --data-directory \"%s\"" : L"\"%s\" %s",
                                      executable, useLocalData ? dataDirectory : arguments))) {
            startup.cb = sizeof(startup);
            if (CreateProcessW(executable, command, NULL, NULL, FALSE, 0, NULL,
                               directory, &startup, &process)) {
                CloseHandle(process.hThread);
                CloseHandle(process.hProcess);
                return 0;
            }
        }
    }

    MessageBoxW(NULL, L"无法打开大工课表。请完整解压 ZIP，并将 app 文件夹和启动程序放在一起。",
                L"大工课表", MB_OK | MB_ICONERROR);
    return 1;
}
