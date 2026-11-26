using WWFrame.Managers.UIManager;
using System;
using NUnit.Framework;
using WWFrame;

public class UIPrefabKeyResolverTests
{
    [UIPrefab("UI/MainMenu")]
    private class Tagged { }
    private class Untagged { }

    [Test]
    public void shouldReturnKeyDeclaredInAttribute()
        => Assert.AreEqual("UI/MainMenu", UIPrefabKeyResolver.Resolve(typeof(Tagged)));

    [Test]
    public void shouldThrowExceptionWhenAttributeMissing()
        => Assert.Throws<InvalidOperationException>(() => UIPrefabKeyResolver.Resolve(typeof(Untagged)));
}
