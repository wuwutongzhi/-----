using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DesktopGame.Tests.Editor
{
    public sealed class DesktopMediaResolverTests
    {
        private readonly List<UnityEngine.Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _created.Count; i++)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private Sprite CreateSprite(string name)
        {
            var tex = new Texture2D(2, 2);
            tex.name = name + "_tex";
            _created.Add(tex);
            var sprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), Vector2.zero);
            sprite.name = name;
            _created.Add(sprite);
            return sprite;
        }

        [Test]
        public void ResolveImageSprite_FollowsPriorityOrder_AndSupportsRemoval()
        {
            var resolver = new DesktopMediaResolver(null, null);
            Assert.IsNull(resolver.ResolveImageSprite(null));
            Assert.IsNull(resolver.ResolveImageSprite(string.Empty));

            var fallbackSprite = CreateSprite("fallback");
            var extraSprite = CreateSprite("extra");
            var runtimeSprite = CreateSprite("runtime");

            resolver.RegisterImageResolver(key => key == "k1" || key == "k2" ? fallbackSprite : null);
            Assert.AreSame(fallbackSprite, resolver.ResolveImageSprite("k1"));

            Func<string, Sprite> extraHandler = key => key == "k1" || key == "k2" ? extraSprite : null;
            resolver.AddImageResolver(extraHandler);
            Assert.AreSame(extraSprite, resolver.ResolveImageSprite("k1"));
            Assert.AreSame(extraSprite, resolver.ResolveImageSprite("k2"));

            resolver.RegisterRuntimeSprite("k1", runtimeSprite);
            Assert.AreSame(runtimeSprite, resolver.ResolveImageSprite("k1"));

            resolver.RemoveImageResolver(extraHandler);
            Assert.AreSame(fallbackSprite, resolver.ResolveImageSprite("k2"));
        }
    }
}
