#nullable enable
using System.Collections.Generic;
using Content.Shared._Moffstation.Rooms;
using Content.Shared.Roles;
using NUnit.Framework;
using Robust.Shared.Prototypes;

namespace Content.Tests.Shared._Moffstation;

[TestOf(typeof(RoomRequirement))]
public sealed class RoomRequirementTest
{
    private static readonly ProtoId<JobPrototype> Chemist = "Chemist";

    [Test]
    [Description("The amount is the minimum or what the jobs and players add up to, whichever is more, rounded up.")]
    [TestCase(1, 0f, null, 3, 80, ExpectedResult = 1)]
    [TestCase(1, 1f, null, 3, 80, ExpectedResult = 3)]
    [TestCase(5, 1f, null, 3, 80, ExpectedResult = 5)]
    [TestCase(0, 0.5f, null, 3, 80, ExpectedResult = 2)]
    [TestCase(0, 0.1f, null, 10, 80, ExpectedResult = 1)]
    [TestCase(1, 0f, 40, 3, 80, ExpectedResult = 2)]
    [TestCase(1, 0f, 40, 3, 81, ExpectedResult = 3)]
    [TestCase(1, 0.5f, 40, 1, 20, ExpectedResult = 1)]
    [TestCase(0, 1f, null, 0, 80, ExpectedResult = 0)]
    public int Amount(int min, float perChemist, int? perPlayers, int chemists, int players)
    {
        var requirement = new RoomRequirement
        {
            Min = min,
            PerJob = new Dictionary<ProtoId<JobPrototype>, float> { [Chemist] = perChemist },
            PerPlayers = perPlayers,
        };

        return requirement.GetAmount(new Dictionary<ProtoId<JobPrototype>, int> { [Chemist] = chemists }, players);
    }
}
