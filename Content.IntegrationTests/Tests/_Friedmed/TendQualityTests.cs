#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Friedmed.Surgery;
using Content.Shared._Friedmed.Wounds;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Friedmed;

public sealed class TendQualityTests : GameTest
{
    private const string DamageTypePrototype = "TendQualityTestsDamageType";
    private const string BodyPrototype = "TendQualityTestsBody";
    private const string OrganPrototype = "TendQualityTestsOrgan";
    private const string OrganCategoryPrototype = "TendQualityTestsOrganCategory";
    private const string WoundPrototype = "TendQualityTestsWound";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: damageType
  id: {DamageTypePrototype}
  name: damage-type-blunt

- type: entity
  id: {BodyPrototype}
  components:
  - type: StatusEffectContainer
  - type: Damageable
  - type: Body
  - type: InitialBody
    organs:
      {OrganCategoryPrototype}: {OrganPrototype}
  - type: WoundableBody
  - type: WoundRegeneration
    damage:
      types:
        {DamageTypePrototype}: -1
    healingBands:
      -0.4: 0
      -0.2: 0.5
      0: 1
      0.2: 2
    worsenMultiplier: 1

- type: entity
  id: {WoundPrototype}
  components:
  - type: StatusEffect
  - type: Wound
    maximumDamage: 100
  - type: HealableWound
  - type: TendableWound

- type: entity
  id: {OrganPrototype}
  components:
  - type: Organ
    category: {OrganCategoryPrototype}
  - type: StatusEffectContainer
  - type: WoundTarget
  - type: Woundable
    potentialWounds:
      {DamageTypePrototype}:
        0: {WoundPrototype}

- type: organCategory
  id: {OrganCategoryPrototype}
";

    [SidedDependency(Side.Server)] private readonly WoundableSystem _sWoundable = default!;

    [Test]
    [RunOnSide(Side.Server)]
    [TestOf(typeof(WoundableSystem))]
    [Description("An untended wound counts as tend quality 0, with required quality = damage / maximum damage.")]
    [TestCase(10, 9.5, TestName = "Untended small wound heals slowly")]
    [TestCase(80, 81, TestName = "Untended large wound worsens")]
    public void UntendedRegeneration(int damage, double expected)
    {
        var (body, wound) = SpawnWounded(damage);

        _sWoundable.RegenerateWound(wound, SComp<WoundRegenerationComponent>(body));

        Assert.That(SComp<WoundComponent>(wound).Damage.GetTotal(), Is.EqualTo(FixedPoint2.New(expected)));
    }

    [Test]
    [RunOnSide(Side.Server)]
    [TestOf(typeof(WoundableSystem))]
    [Description("One regeneration interval heals or holds a tended wound by the band its tend quality falls in.")]
    [TestCase(50, 0.2f, 50, TestName = "Tend 0.3 below required holds")]
    [TestCase(80, 0.9f, 79, TestName = "Tend 0.1 above required heals normally")]
    [TestCase(80, 1.1f, 78, TestName = "Tend 0.3 above required heals fast")]
    public void TendedRegeneration(int damage, float quality, double expected)
    {
        var (body, wound) = SpawnWounded(damage);
        _sWoundable.TendWound(wound, quality, TendTier.General, TimeSpan.Zero);

        _sWoundable.RegenerateWound(wound, SComp<WoundRegenerationComponent>(body));

        Assert.That(SComp<WoundComponent>(wound).Damage.GetTotal(), Is.EqualTo(FixedPoint2.New(expected)));
    }

    [Test]
    [RunOnSide(Side.Server)]
    [TestOf(typeof(WoundableSystem))]
    [Description("A tend blocks lower tiers until its block time passes, and never blocks its own tier or higher ones.")]
    public void LowerTiersWaitForTheBlock()
    {
        var (_, blocked) = SpawnWounded(50);
        _sWoundable.TendWound(blocked, 0.9f, TendTier.General, TimeSpan.FromMinutes(5));

        var (_, unblocked) = SpawnWounded(50);
        _sWoundable.TendWound(unblocked, 0.9f, TendTier.General, TimeSpan.Zero);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_sWoundable.CanTend(blocked, TendTier.Topical), Is.False);
            Assert.That(_sWoundable.CanTend(blocked, TendTier.General), Is.True);
            Assert.That(_sWoundable.CanTend(blocked, TendTier.Specialized), Is.True);
            Assert.That(_sWoundable.CanTend(unblocked, TendTier.Topical), Is.True);
        }
    }

    [Test]
    [TestOf(typeof(SurgeryProcedurePrototype))]
    [Description("Every wound treatment needs at least one tool and at least one consumable.")]
    public void TreatmentsNeedToolAndConsumable()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var procedure in SProtoMan.EnumeratePrototypes<SurgeryProcedurePrototype>().Where(p => p.Tier != null))
            {
                Assert.That(procedure.Steps.Any(step => step.Tool != null), $"{procedure.ID} has no tool step.");
                Assert.That(procedure.Steps.Any(step => step.Consumable != null), $"{procedure.ID} has no consumable step.");
            }
        }
    }

    [Test]
    [TestOf(typeof(SurgeryProcedurePrototype))]
    [Description("Every surgery step takes exactly one of a tool, a consumable or an item to insert, so it can be done.")]
    public void StepsTakeOneItem()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var procedure in SProtoMan.EnumeratePrototypes<SurgeryProcedurePrototype>())
            {
                for (var i = 0; i < procedure.Steps.Count; i++)
                {
                    var step = procedure.Steps[i];
                    var kinds = (step.Tool != null ? 1 : 0) + (step.Consumable != null ? 1 : 0) + (step.Insert != null ? 1 : 0);
                    Assert.That(kinds, Is.EqualTo(1), $"{procedure.ID} step {i} needs exactly one of tool, consumable or insert.");
                }
            }
        }
    }

    private (EntityUid Body, Entity<TendableWoundComponent> Wound) SpawnWounded(int damage)
    {
        var body = SSpawn(BodyPrototype);
        var organ = SQueryList<OrganComponent>().Single(o => o.Comp.Body == body).Owner;
        Assume.That(_sWoundable.TryWound((organ, SComp<WoundableComponent>(organ)),
                WoundPrototype,
                new DamageSpecifier { DamageDict = { { DamageTypePrototype, damage } } }),
            Is.True);

        return (body, _sWoundable.GetTendableWounds(organ).Single());
    }
}
