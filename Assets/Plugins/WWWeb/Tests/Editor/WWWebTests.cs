using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WWWeb;
using WWWeb.Editor;

namespace WWWeb.Tests.Editor
{
    public sealed class WWWebTests
    {
        private sealed class FakeWebContext : IWebExternalContext
        {
            public readonly Dictionary<string, string> Flags = new(StringComparer.OrdinalIgnoreCase);
            public readonly List<(string key, string payload, string url)> Signals = new();

            public bool IsConditionMet(string conditionKey, string expectedValue) =>
                !string.IsNullOrWhiteSpace(conditionKey) &&
                Flags.TryGetValue(conditionKey, out var actual) &&
                (string.IsNullOrEmpty(expectedValue) || string.Equals(actual, expectedValue, StringComparison.OrdinalIgnoreCase));

            public void OnSignal(string signalKey, string payload, WebNavigationEntry entry) =>
                Signals.Add((signalKey, payload, entry?.Address));
        }

        private WebSiteCatalog _catalog;

        [SetUp]
        public void SetUp() => _catalog = ScriptableObject.CreateInstance<WebSiteCatalog>();

        [TearDown]
        public void TearDown()
        {
            if (_catalog != null) UnityEngine.Object.DestroyImmediate(_catalog);
        }

        private static void SetField(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(f, $"Missing field {name} on {target.GetType().Name}");
            f.SetValue(target, value);
        }

        [Test]
        public void Session_Conditions_NavigatedEvent_VisitSignal_And_History()
        {
            var secretPage = new WebPageDefinition("secret.local/lab", "秘密实验室");
            SetField(secretPage, "_aliases", new[] { "lab" });
            SetField(secretPage, "_requiredConditionKey", "story.day");
            SetField(secretPage, "_requiredConditionValue", "2");
            SetField(secretPage, "_onVisitSignalKey", "web.visited.lab");
            SetField(secretPage, "_onVisitSignalPayload", "secret");

            var publicNews = new WebNewsEntry();
            SetField(publicNews, "_title", "公开新闻");
            SetField(publicNews, "_target", "home.local");

            var lockedNews = new WebNewsEntry();
            SetField(lockedNews, "_title", "第二天头条");
            SetField(lockedNews, "_target", "secret.local/lab");
            SetField(lockedNews, "_requiredConditionKey", "story.day");
            SetField(lockedNews, "_requiredConditionValue", "2");

            SetField(_catalog, "_pages", new[] { secretPage });
            SetField(_catalog, "_news", new[] { publicNews, lockedNews });

            var ctx = new FakeWebContext();
            var session = new WebBrowserSession(_catalog, ctx);
            var visitedUrls = new List<string>();
            session.Navigated += entry => visitedUrls.Add(entry.Address);

            // Day 1: secret page & locked news unavailable
            Assert.AreEqual(1, session.GetVisibleNews().Count);
            var blocked = session.Navigate("lab");
            Assert.IsTrue(blocked.IsError);
            Assert.AreEqual(0, ctx.Signals.Count);

            // Day 2: unlocked, emits visit signal on forward navigation, not on GoBack
            ctx.Flags["story.day"] = "2";
            Assert.AreEqual(2, session.GetVisibleNews().Count);

            session.OpenHome();
            var opened = session.Navigate("lab");
            Assert.IsFalse(opened.IsError);
            Assert.AreEqual("secret.local/lab", opened.Address);
            Assert.AreEqual(1, ctx.Signals.Count);
            Assert.AreEqual("web.visited.lab", ctx.Signals[0].key);

            Assert.IsTrue(session.CanGoBack);
            session.GoBack();
            Assert.IsTrue(session.Current.IsHome);
            Assert.AreEqual(1, ctx.Signals.Count);
            Assert.GreaterOrEqual(visitedUrls.Count, 4);
        }

        [Test]
        public void Validator_DetectsBrokenLinksAndDuplicateUrls()
        {
            var p1 = new WebPageDefinition("a.local", "页面A");
            var brokenLink = new WebPageLink();
            SetField(brokenLink, "_label", "坏链接");
            SetField(brokenLink, "_target", "missing.local");
            SetField(p1, "_links", new[] { brokenLink });

            var p2 = new WebPageDefinition("a.local", "重复页面");
            SetField(_catalog, "_pages", new[] { p1, p2 });

            var issues = WebSiteCatalogValidator.Validate(_catalog);
            Assert.IsTrue(issues.Exists(m => m.Contains("相同的地址")));
            Assert.IsTrue(issues.Exists(m => m.Contains("坏链接")));
        }
    }
}
