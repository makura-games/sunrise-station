#nullable enable

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Content.Client._Sunrise.Shipyard.UI;
using Content.Shared._Sunrise.Shipyard.BUI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;

namespace Content.IntegrationTests._Sunrise.Shipyard;

public sealed partial class ShipyardSystemTest
{
    [TestCase("ru-RU")]
    [TestCase("en-US")]
    public async Task WindowShowsCurrencyOnceAndFormatsPricesAndDiscounts(string culture)
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        var loc = client.ResolveDependency<ILocalizationManager>();
        CultureInfo? previous = null;
        ShipyardConsoleMenu menu = default!;
        await client.WaitPost(() =>
        {
            previous = loc.DefaultCulture;
            loc.SetCulture(CultureInfo.GetCultureInfo(culture));
            menu = new ShipyardConsoleMenu();
        });
        try
        {
            foreach (var amount in new[] { 0, 1, 2, 5, 21 })
            {
                await client.WaitPost(() =>
                {
                    menu.UpdateState(new ShipyardConsoleInterfaceState("Cargo", amount, "SalvageTicket", true,
                        "SalvageShipMining", 675, 0.75f, 0.75f, false,
                        new List<ShipyardVesselData> { new("SalvageShipMining", 900, 1200, 25, 0.75f, false) }));
                });
                await client.WaitAssertion(() =>
                {
                    Assert.That(menu.FindControl<Label>("BalanceLabel").Text, Is.EqualTo(amount.ToString(CultureInfo.InvariantCulture)));
                    Assert.That(menu.FindControl<Label>("BalanceTitle").Text, Is.EqualTo(culture == "ru-RU" ? "Тикеты:" : "Tickets:"));
                });
            }
            await client.WaitAssertion(() =>
            {
                var labels = EnumerateShipyardLabels(menu).Select(label => label.Text).ToArray();
                Assert.That(labels, Does.Contain("900"));
                Assert.That(labels, Does.Contain(culture == "ru-RU" ? "Возврат: 675" : "Return: 675"));
                Assert.That(labels.Count(text => text == (culture == "ru-RU" ? "Тикеты:" : "Tickets:")), Is.EqualTo(1));
                Assert.That(labels, Does.Contain(culture == "ru-RU" ? "Комиссия продажи: 25%" : "Sale commission: 25%"));
                Assert.That(labels.Count(text => text == (culture == "ru-RU" ? "Комиссия продажи: 25%" : "Sale commission: 25%")), Is.EqualTo(1));
                Assert.That(labels, Does.Contain(culture == "ru-RU" ? "(25% скидка!)" : "(25% off!)"));
                Assert.That(labels.Any(text => text?.Contains("{$") == true), Is.False);
            });
        }
        finally
        {
            await client.WaitPost(() =>
            {
                menu.Dispose();
                loc.DefaultCulture = previous;
            });
        }
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Label> EnumerateShipyardLabels(Control control)
    {
        if (control is Label label)
            yield return label;

        foreach (var child in control.Children)
        foreach (var descendant in EnumerateShipyardLabels(child))
            yield return descendant;
    }
}
