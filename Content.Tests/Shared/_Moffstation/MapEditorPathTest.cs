#nullable enable
using Content.Shared._Moffstation.Mapping;
using NUnit.Framework;

namespace Content.Tests.Shared._Moffstation;

[TestOf(typeof(MapEditorFileSystem))]
public sealed class MapEditorPathTest
{
    [Test]
    [Description("Only map files inside the map folder are accepted.")]
    [TestCase("/Maps/example.yml", ExpectedResult = "/Maps/example.yml")]
    [TestCase("Maps/_Moffstation/example.yml", ExpectedResult = "/Maps/_Moffstation/example.yml")]
    [TestCase("/Maps/../Prototypes/example.yml", ExpectedResult = null)]
    [TestCase("/Maps/../../example.yml", ExpectedResult = null)]
    [TestCase("/Prototypes/example.yml", ExpectedResult = null)]
    [TestCase("/MapsOther/example.yml", ExpectedResult = null)]
    [TestCase("/Maps/", ExpectedResult = null)]
    [TestCase("/Maps/exa:mple.yml", ExpectedResult = null)]
    [TestCase("/", ExpectedResult = null)]
    [TestCase("", ExpectedResult = null)]
    [TestCase("/Maps/example.txt", ExpectedResult = null)]
    [TestCase("/Maps/.yml", ExpectedResult = null)]
    [TestCase("/Maps\\..\\example.yml", ExpectedResult = null)]
    public string? MapPaths(string text)
    {
        return MapEditorFileSystem.GetMapPath(text)?.CanonPath;
    }
}
