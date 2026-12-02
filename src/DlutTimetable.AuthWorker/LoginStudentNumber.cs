using System.Text.Json;
using DlutTimetable.Contracts;
using DlutTimetable.Infrastructure.Academic;
using Microsoft.Web.WebView2.Core;

namespace DlutTimetable.AuthWorker;

internal static class LoginStudentNumber
{
    private const string ssoLogin="https://sso.dlut.edu.cn/cas/login";

    public static async Task AttachAsync(CoreWebView2 core,SchoolAccessPolicy access,Action<string?> receive)
    {
        var pages=new HashSet<string>(StringComparer.Ordinal);
        if(access.AllowedNavigation(ssoLogin))pages.Add(ssoLogin);
        if(access.WebVpnGranted)
        {
            pages.Add(SchoolNavigation.WebVpnLogin);
            if(pages.Contains(ssoLogin))pages.Add(access.TransportFor(new(ssoLogin),true));
        }
        core.Settings.IsWebMessageEnabled=true;
        core.WebMessageReceived+=(_,e)=>
        {
            if(!Uri.TryCreate(e.Source,UriKind.Absolute,out var source) || !pages.Contains(source.GetLeftPart(UriPartial.Path).TrimEnd('/'))
                || source.UserInfo.Length!=0)return;
            var json=e.WebMessageAsJson;
            if(json.Length is <2 or >18)return;
            if(json=="null"){receive(null);return;}
            if(json[0]!='"' || json[^1]!='"')return;
            var number=json[1..^1];
            if(number.Length is >=8 and <=16 && number.All(char.IsAsciiDigit))receive(number);
        };

        // Read the verified login page's user-name field only. No password, OTP,
        // form serialization, storage, cookies, or request data is accessed.
        await core.AddScriptToExecuteOnDocumentCreatedAsync("""
            (() => {
                if (window.top !== window || !PAGES.includes(location.origin + location.pathname.replace(/\/$/, ''))) return;
                const selectors = [
                    'input#un', 'input[autocomplete~="username"]', 'input[name="username" i]',
                    'input[id="username" i]', 'input[name="studentNo" i]'
                ];
                const isUsername = field => field instanceof HTMLInputElement &&
                    ['text', 'tel', 'number', 'email'].includes(field.type) &&
                    selectors.some(selector => field.matches(selector));
                const report = field => {
                    if (!isUsername(field)) return;
                    const number = field.value.trim();
                    chrome.webview.postMessage(/^[0-9]{8,16}$/.test(number) ? number : null);
                };
                document.addEventListener('input', event => report(event.target), true);
                document.addEventListener('change', event => report(event.target), true);
                document.addEventListener('submit', event => {
                    const field = Array.from(event.target.querySelectorAll(selectors.join(','))).find(isUsername);
                    report(field);
                }, true);
                document.addEventListener('click', event => {
                    if (event.target instanceof Element &&
                        event.target.closest('#index_login_btn, button[type="submit"], input[type="submit"]'))
                        report(Array.from(document.querySelectorAll(selectors.join(','))).find(isUsername));
                }, true);
            })();
            """.Replace("PAGES",JsonSerializer.Serialize(pages),StringComparison.Ordinal));
    }
}
