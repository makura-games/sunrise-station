#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Disease.Components;
using Content.Server._Sunrise.Disease.Systems;
using Content.Server.Polymorph.Systems;
using Content.Shared._Sunrise.Disease.Prototypes;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Disease;

/// <summary>
/// Проверяет, что болезни и иммунитет переезжают вместе с носителем в новое тело и возвращаются при откате.
/// </summary>
[TestFixture]
[TestOf(typeof(DiseaseSystem))]
public sealed class DiseasePolymorphTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: DiseasePolymorphTestHost
  components:
  - type: DiseaseHost
  - type: MobState

- type: entity
  id: DiseasePolymorphTestForm
  components:
  - type: MobState

- type: polymorph
  id: DiseasePolymorphTestMorph
  configuration:
    entity: DiseasePolymorphTestForm
    forced: true
    inventory: None

- type: diseaseSymptom
  id: DiseasePolymorphTestSymptom
  name: disease-test-symptom-name
  suppressClaim: disease-test-symptom-claim
  unstableClaim: disease-test-symptom-unstable
  probability: 0
  effects: []

- type: disease
  id: DiseasePolymorphTestStrain
  name: disease-test-strain-name
  rollStrain: false
  routes: [ Contact ]
  stages:
  - minSymptoms: 0
    maxSymptoms: 0
  - minSymptoms: 1
    maxSymptoms: 1
    symptomPool:
    - symptom: DiseasePolymorphTestSymptom
";

    [Test]
    [Description("moves diseases and immunities to the polymorphed body and back on revert")]
    public async Task DiseaseFollowsPolymorph()
    {
        var server = Pair.Server;
        var mapData = await Pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var disease = SEntMan.System<DiseaseSystem>();
            var registry = SEntMan.System<DiseaseRegistrySystem>();
            var polymorph = SEntMan.System<PolymorphSystem>();

            var host = SSpawnAtPosition("DiseasePolymorphTestHost", mapData.GridCoords);
            var sick = registry.CreateStrain("DiseasePolymorphTestStrain");
            var cured = registry.CreateStrain("DiseasePolymorphTestStrain");
            Assert.That(sick, Is.Not.Null, "Реестр не выдал штамм по тестовому прототипу.");
            Assert.That(cured, Is.Not.Null, "Реестр не выдал штамм по тестовому прототипу.");

            var sickUid = sick!.Value;
            var curedUid = cured!.Value;

            Assert.That(disease.Infect(host, sickUid), Is.True, "Заражение не состоялось.");
            Assert.That(disease.TrySetStage(host, sickUid, 1), Is.True);
            Assert.That(disease.TryGetDisease(host, sickUid, out var instance), Is.True);

            disease.GrantImmunity(host, curedUid, new DiseaseImmunityPolicy { Type = DiseaseImmunityType.Permanent });

            var form = polymorph.PolymorphEntity(host, "DiseasePolymorphTestMorph");
            Assert.That(form, Is.Not.Null, "Превращение не состоялось.");

            var formUid = form!.Value;

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<DiseaseCarrierComponent>(host), Is.False,
                    "На паузнутом теле болезнь оставаться не должна.");
                Assert.That(disease.TryGetDisease(formUid, sickUid, out var moved), Is.True,
                    "Болезнь обязана переехать в новое тело.");
                Assert.That(moved, Is.SameAs(instance), "Переезжает тот же экземпляр, со стадией и симптомами.");
                Assert.That(disease.HasImmunity(formUid, curedUid), Is.True, "Иммунитет обязан переехать вместе с носителем.");
                Assert.That(disease.HasImmunity(host, curedUid), Is.False);
            });

            Assert.That(polymorph.Revert(formUid), Is.EqualTo(host), "Откат не вернул исходное тело.");

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<DiseaseCarrierComponent>(formUid), Is.False,
                    "После отката болезнь не должна остаться на временном теле.");
                Assert.That(disease.TryGetDisease(host, sickUid, out var returned), Is.True,
                    "Болезнь обязана вернуться в исходное тело.");
                Assert.That(returned, Is.SameAs(instance));
                Assert.That(returned!.Stage, Is.EqualTo(1), "Стадия при переезде не сбрасывается.");
                Assert.That(disease.HasImmunity(host, curedUid), Is.True, "Иммунитет обязан вернуться при откате.");
            });
        });
    }
}
