using NUnit.Framework;
using UnityEngine;

public class BuildElementTests
{
    [Test]
    public void NewBuildElement_DefaultsToFoundationWithoutAnchors()
    {
        GameObject gameObject = new GameObject("TestElement");
        BuildElement element = gameObject.AddComponent<BuildElement>();

        Assert.AreEqual(BuildElementType.Foundation, element.type);
        Assert.IsNull(element.wallAnchors);
        Assert.IsNull(element.windowAnchors);
        Assert.IsNull(element.topOverlapAnchors);

        Object.DestroyImmediate(gameObject);
    }
}
