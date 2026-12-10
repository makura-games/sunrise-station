#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Disease.Components;
using Content.Server._Sunrise.Disease.Systems;
using Content.Shared._Sunrise.Disease.Events;
using Content.Shared._Sunrise.Disease.Prototypes;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Disease;

/// <summary>
/// Проводит болезнь по всему кругу: заражение, стадия, лечение, откат, иммунитет, повторное заражение.
/// </summary>
/// <remarks>
/// Полный круг ведётся через публичный API, а естественный откат проверяется на таймере:
/// с секундной обработкой и нулевым шансом отката он детерминирован.
/// </remarks>
[TestFixture]
[TestOf(typeof(DiseaseSystem))]
public sealed class DiseaseLifecycleTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: DiseaseTestHost
  components:
  - type: DiseaseHost
  - type: MobState

- type: diseaseSymptom
  id: DiseaseTestSymptom
  name: disease-test-symptom-name
  suppressClaim: disease-test-symptom-claim
  unstableClaim: disease-test-symptom-unstable
  probability: 0
  effects: []

- type: disease
  id: DiseaseTestStrain
  name: disease-test-strain-name
  rollStrain: false
  routes: [ Contact ]
  cureThreshold: 10
  immunity:
    type: Permanent
  stages:
  - minSymptoms: 0
    maxSymptoms: 0
  - minSymptoms: 1
    maxSymptoms: 1
    symptomPool:
    - symptom: DiseaseTestSymptom

- type: disease
  id: DiseaseTestTimedRegression
  name: disease-test-strain-name
  rollStrain: false
  routes: [ Contact ]
  cureThreshold: 10
  processInterval: 1
  immunity:
    type: Permanent
  regression:
    minDuration: 0
    chance: 0
    maxDuration: 1
  stages:
  - minSymptoms: 0
    maxSymptoms: 0
  - minSymptoms: 1
    maxSymptoms: 1
    symptomPool:
    - symptom: DiseaseTestSymptom

# Без шанса и потолка откат идёт только через фолбэк ShouldRegress.
- type: disease
  id: DiseaseTestStubbornRegression
  name: disease-test-strain-name
  rollStrain: false
  routes: [ Contact ]
  cureThreshold: 10
  processInterval: 1
  immunity:
    type: Permanent
  regression:
    minDuration: 0
    chance: 0
  stages:
  - minSymptoms: 0
    maxSymptoms: 0
  - minSymptoms: 1
    maxSymptoms: 1
    symptomPool:
    - symptom: DiseaseTestSymptom
";

    [Test]
    [Description("drives a disease through infection, staging, treatment, regression and immunity")]
    public async Task FullCycle()
    {
        var server = Pair.Server;
        var mapData = await Pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var disease = SEntMan.System<DiseaseSystem>();
            var registry = SEntMan.System<DiseaseRegistrySystem>();

            var host = SSpawnAtPosition("DiseaseTestHost", mapData.GridCoords);
            var strain = registry.CreateStrain("DiseaseTestStrain");
            Assert.That(strain, Is.Not.Null, "Реестр не выдал штамм по тестовому прототипу.");

            var strainUid = strain!.Value;

            Assert.Multiple(() =>
            {
                Assert.That(disease.CanInfect(host, strainUid, DiseaseTransmissionRoute.Contact), Is.True,
                    "Здоровый носитель должен быть пригоден для заражения.");
                Assert.That(disease.HasDisease(host, strainUid), Is.False);
            });

            Assert.That(disease.Infect(host, strainUid), Is.True, "Заражение не состоялось.");

            Assert.Multiple(() =>
            {
                Assert.That(disease.HasDisease(host, strainUid), Is.True);
                Assert.That(disease.Infect(host, strainUid), Is.False,
                    "Одна и та же болезнь не должна попадать к носителю дважды.");
            });

            Assert.That(disease.TryGetDisease(host, strainUid, out var instance), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(instance!.Stage, Is.EqualTo(0), "Заражение начинается с инкубации.");
                Assert.That(instance.Symptoms, Is.Empty, "На инкубации симптомов быть не должно.");
            });

            // Стадия вперёд: пул стадии выдаёт ровно один симптом.
            Assert.That(disease.TrySetStage(host, strainUid, 1), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(instance!.Stage, Is.EqualTo(1));
                Assert.That(instance.Symptoms, Has.Count.EqualTo(1));
                Assert.That(instance.Symptoms[0].Symptom.Id, Is.EqualTo("DiseaseTestSymptom"));
                Assert.That(instance.Symptoms[0].Stage, Is.EqualTo(1),
                    "Симптом обязан помнить стадию, на которой его вытянули.");
            });

            // Откат стадии снимает симптомы, выбранные на покинутой стадии.
            Assert.That(disease.TrySetStage(host, strainUid, 0), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(instance!.Stage, Is.EqualTo(0));
                Assert.That(instance.Symptoms, Is.Empty, "Откат ниже стадии симптома должен его снять.");
            });

            // Прогресса ниже порога на выздоровление не хватает.
            disease.AddCureProgress(host, 1f);

            Assert.Multiple(() =>
            {
                Assert.That(instance!.CureProgress, Is.EqualTo(1f));
                Assert.That(instance.Recovering, Is.False, "До порога болезнь отступать не должна.");
            });

            disease.AddCureProgress(host, 9f);

            Assert.Multiple(() =>
            {
                Assert.That(instance!.Recovering, Is.True, "На пороге болезнь обязана начать отступать.");
                Assert.That(instance.RecoveryReason, Is.EqualTo(DiseaseCureReason.Treatment));
                Assert.That(disease.HasImmunity(host, strainUid), Is.False,
                    "Иммунитет выдаётся только по завершении выздоровления.");
            });

            Assert.That(disease.TryCure(host, strainUid, DiseaseCureReason.Treatment), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(disease.HasDisease(host, strainUid), Is.False, "Излеченная болезнь должна уйти.");
                Assert.That(SEntMan.HasComponent<DiseaseCarrierComponent>(host), Is.False,
                    "С уходом последней болезни носитель перестаёт быть носителем.");
                Assert.That(disease.HasImmunity(host, strainUid), Is.True, "Лечение обязано дать иммунитет.");
            });

            Assert.Multiple(() =>
            {
                Assert.That(disease.CanInfect(host, strainUid, DiseaseTransmissionRoute.Contact), Is.False,
                    "Иммунитет обязан отбивать повторное заражение.");
                Assert.That(disease.TryInfect(host, strainUid, DiseaseTransmissionRoute.Contact, chance: 1f), Is.False);
                Assert.That(disease.HasDisease(host, strainUid), Is.False);
            });
        });
    }

    [Test]
    [TestCase("DiseaseTestTimedRegression")]
    [TestCase("DiseaseTestStubbornRegression")]
    [Description("lets a treated disease regress on its own timer down to a cure with immunity")]
    public async Task NaturalRegression(string strainId)
    {
        var server = Pair.Server;
        var mapData = await Pair.CreateTestMap();

        var disease = SEntMan.System<DiseaseSystem>();
        EntityUid host = default;
        EntityUid strainUid = default;

        await server.WaitAssertion(() =>
        {
            var registry = SEntMan.System<DiseaseRegistrySystem>();

            host = SSpawnAtPosition("DiseaseTestHost", mapData.GridCoords);
            var strain = registry.CreateStrain(strainId);
            Assert.That(strain, Is.Not.Null, "Реестр не выдал штамм по тестовому прототипу.");

            strainUid = strain!.Value;

            Assert.That(disease.Infect(host, strainUid), Is.True, "Заражение не состоялось.");
            Assert.That(disease.TrySetStage(host, strainUid, 1), Is.True);

            disease.AddCureProgress(host, 10f);

            Assert.That(disease.TryGetDisease(host, strainUid, out var instance), Is.True);
            Assert.That(instance!.Recovering, Is.True, "На пороге болезнь обязана начать отступать.");
        });

        await RunSeconds(10);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(disease.HasDisease(host, strainUid), Is.False,
                    "Отступающая болезнь обязана сама откатиться до излечения.");
                Assert.That(SEntMan.HasComponent<DiseaseCarrierComponent>(host), Is.False,
                    "С уходом последней болезни носитель перестаёт быть носителем.");
                Assert.That(disease.HasImmunity(host, strainUid), Is.True,
                    "Законченный курс лечения обязан дать иммунитет.");
            });
        });
    }
}
