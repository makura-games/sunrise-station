using Content.IntegrationTests.Fixtures;
using Content.Server.Cargo.Systems;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Pirates;

[TestFixture]
public sealed class PirateBountyPartialTagsTest : GameTest
{
    [Test]
    public async Task PartialTagsPreserveBountiesAndExistingTags()
    {
        var map = await Pair.CreateTestMap();
        var server = Pair.Server;
        var cases = new (string Bounty, string Prototype, bool Accepted, string[] ExistingTags)[]
        {
            ("PirateBountyCaptainGloves", "ClothingHandsGlovesCaptain", true, ["ClothMade", "WhitelistChameleon"]),
            ("PirateBountyCaptainGloves", "ClothingHandsGlovesColorYellow", false, []),
            ("PirateBountySalvGas", "ClothingMaskGasExplorer", true, ["HamsterWearable", "FaceCovered", "WhitelistChameleon"]),
            ("PirateBountySalvGas", "ClothingMaskGas", false, []),
            ("PirateBountyRDHardsuit", "ClothingOuterHardsuitRd", true, ["Hardsuit", "HighRiskItem", "FullBodyOuter", "WhitelistChameleonSuit"]),
            ("PirateBountyMedicalFabBoard", "MedicalTechFabCircuitboard", true, ["Board"]),
            ("PirateBountyArtifactAnalyzer", "ArtifactAnalyzerMachineCircuitboard", true, ["Board"]),
            ("PirateBountyGyro", "GyroscopeMachineCircuitboard", true, ["Board"]),
            ("PirateBountyGyro", "Gyroscope", true, ["Structure"]),
            ("PirateBountyGyro", "Thruster", false, ["Structure"]),
            ("PirateBountyGravGen", "MiniGravityGeneratorCircuitboard", true, ["Board"]),
            ("PirateBountyGravGen", "GyroscopeMachineCircuitboard", false, ["Board"]),
            ("PirateBountyGold", "IngotGold", true, ["Ingot", "ConstructionMaterial"]),
            ("PirateBountyGold", "IngotGold1", true, ["Ingot", "ConstructionMaterial"]),
            ("PirateBountyEnforcer", "WeaponShotgunEnforcer", true, []),
            ("PirateBountyEnforcer", "WeaponShotgunEnforcerRubber", true, []),
            ("PirateBountyEnforcer", "WeaponShotgunKammerer", false, []),
            ("PirateBountyAlcohol", "BoozeDispenserEmpty", true, []),
            ("PirateBountyAlcohol", "BoozeDispenser", true, []),
            ("PirateBountyAlcohol", "SodaDispenser", false, []),
            ("PirateBountyHydroTray", "hydroponicsTray", true, ["NoPaint"]),
            ("PirateBountyHydroTray", "HydroponicsTrayEmpty", true, ["NoPaint"]),
            ("PirateBountyHydroTray", "hydroponicsSoil", false, []),
            ("PirateBountyAutolathe", "Autolathe", true, ["Structure"]),
            ("PirateBountyAutolathe", "AutolatheHyperConvection", true, ["Structure"]),
            ("PirateBountyAutolathe", "Protolathe", false, ["Structure"]),
            ("PirateBountyHotplate", "ChemistryHotplate", true, ["Structure"]),
            ("PirateBountyOreBox", "OreBox", true, ["Structure"]),
            ("PirateBountyRTG", "GeneratorRTG", true, ["Structure"]),
            ("PirateBountyRTG", "GeneratorRTGDamaged", true, ["Structure"]),
            ("PirateBountyRTG", "PortableGeneratorPacman", false, ["Structure"]),
            ("PirateBountyThruster", "Thruster", true, ["Structure"]),
            ("PirateBountyThruster", "Gyroscope", false, ["Structure"]),
        };

        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var cargo = entities.System<CargoSystem>();
            var tags = entities.System<TagSystem>();
            foreach (var (bountyId, prototypeId, accepted, existingTags) in cases)
            {
                var entity = entities.SpawnEntity(prototypeId, map.GridCoords);
                var bounty = prototypes.Index<CargoBountyPrototype>(bountyId);
                Assert.That(cargo.IsValidBountyEntry(entity, bounty.Entries[0]), Is.EqualTo(accepted),
                    $"{prototypeId}: {bountyId}");
                foreach (var tag in existingTags)
                    Assert.That(tags.HasTag(entity, new ProtoId<TagPrototype>(tag)), Is.True, $"{prototypeId}: {tag}");
            }
        });
    }
}
