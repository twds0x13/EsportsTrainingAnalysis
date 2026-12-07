using System.Net;

namespace EsportsTraining.Client.Networking
{
    public static class OidcBrowserPage
    {
        public static string Build(string title, string message)
        {
            return @"<!doctype html><html lang=""zh-CN""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1""><meta name=""referrer"" content=""no-referrer""><title>电竞训练分析 · 登录</title>
<style>
:root{color-scheme:dark;font-family:'Source Han Sans SC','Microsoft YaHei UI','Microsoft YaHei',sans-serif;background:#18232b;color:#edf2f6}
*{box-sizing:border-box}body{margin:0;min-height:100svh;display:grid;place-items:center;padding:28px}main{width:min(100%,560px)}
header{display:flex;align-items:center;gap:13px;font-size:17px;color:#afbfcc;margin-bottom:64px}.mark{display:grid;grid-template-columns:repeat(3,6px);gap:4px}.mark i{width:6px;height:6px;background:#afbfcc}.mark i:nth-child(5){background:#8bb6ff}
h1{font-size:clamp(25px,5vw,34px);font-weight:500;line-height:1.5;margin:0 0 18px}p{color:#afbfcc;font-size:17px;line-height:1.9;max-width:32em;margin:0}footer{margin-top:44px;padding-top:22px;border-top:1px solid #40515e;font-size:13px;color:#afbfcc}
</style></head><body><main><header><span class=""mark"" aria-hidden=""true""><i></i><i></i><i></i><i></i><i></i><i></i><i></i><i></i><i></i></span>电竞训练分析</header><h1>" + WebUtility.HtmlEncode(title) + "</h1><p>" + WebUtility.HtmlEncode(message) + @"</p><footer>浏览器授权步骤结束后，请在客户端中继续操作。</footer></main></body></html>";
        }
    }
}
