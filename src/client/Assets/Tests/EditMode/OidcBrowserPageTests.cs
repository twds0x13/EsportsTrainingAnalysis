using EsportsTraining.Client.Networking;
using NUnit.Framework;

namespace EsportsTraining.Client.Tests
{
    public sealed class OidcBrowserPageTests
    {
        [Test]
        public void CallbackPageUsesLocalStylesAndEscapesSuppliedText()
        {
            var html = OidcBrowserPage.Build("<script>alert(1)</script>", "A&B <img src=x>");
            StringAssert.Contains("lang=\"zh-CN\"", html); StringAssert.Contains("#18232b", html);
            StringAssert.Contains("&lt;script&gt;", html); StringAssert.Contains("A&amp;B &lt;img", html);
            StringAssert.DoesNotContain("<script>", html); StringAssert.DoesNotContain("Login completed", html);
            StringAssert.DoesNotContain("<link ", html); StringAssert.DoesNotContain("<script src", html);
        }
    }
}
