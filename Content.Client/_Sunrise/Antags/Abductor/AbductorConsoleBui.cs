using Content.Shared._Sunrise.Antags.Abductor;
using JetBrains.Annotations;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes;
using static Content.Shared.Pinpointer.SharedNavMapSystem;
using static Robust.Client.UserInterface.Control;
using Content.Shared.Weapons.Ranged;

namespace Content.Client._Sunrise.Antags.Abductor;

[UsedImplicitly]
public sealed partial class AbductorConsoleBui : BoundUserInterface
{
    [Dependency] private IPrototypeManager _protoManager = default!;

    [ViewVariables]
    private AbductorConsoleWindow? _window;
    [ViewVariables]
    private bool armorDisabled = false;
    [ViewVariables]
    private bool armorLocked = false;
    [ViewVariables]
    private AbductorArmorModeType armorMode = AbductorArmorModeType.Stealth;
    [ViewVariables]
    private int balance = 0;
    public AbductorConsoleBui(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {

    }
    protected override void Open()
    {
        base.Open();
        UpdateState(State);
    }

    protected override void UpdateState(BoundUserInterfaceState? state)
    {
        if (state is AbductorConsoleBuiState s)
            Update(s);
    }

    private void Update(AbductorConsoleBuiState state)
    {
        var firstOpen = _window == null;
        TryInitWindow();

        if (firstOpen)
            View(ViewType.Teleport);

        RefreshUI();

        if (!_window!.IsOpen)
            _window.OpenCentered();
    }

    private void TryInitWindow()
    {
        if (_window != null) return;
        _window = new AbductorConsoleWindow();
        _window.OnClose += Close;
        _window.Title = Loc.GetString("abductor-console-window");

        _window.TeleportTabButton.OnPressed += _ => View(ViewType.Teleport);

        _window.ExperimentTabButton.OnPressed += _ => View(ViewType.Experiment);

        _window.ArmorControlTabButton.OnPressed += _ => View(ViewType.ArmorControl);

        _window.ShopTabButton.OnPressed += _ => View(ViewType.Shop);

        _window.SelectAppearanceButton.OnPressed += _ => SendMessage(new AbductorOpenAppearanceSelectorMessage());

        _window.CombatModeButton.OnPressed += _ => {
            SendMessage(new AbductorVestModeChangeBuiMsg()
            {
                Mode = AbductorArmorModeType.Combat,
            });
        };

        _window.StealthModeButton.OnPressed += _ => {
            SendMessage(new AbductorVestModeChangeBuiMsg()
            {
                Mode = AbductorArmorModeType.Stealth,
            });
        };

        if (armorMode == AbductorArmorModeType.Combat)
        {
            _window.CombatModeButton.Disabled = true;
            _window.StealthModeButton.Disabled = false;
        }
        else
        {
            _window.CombatModeButton.Disabled = false;
            _window.StealthModeButton.Disabled = true;
        }

        _window.LockArmorButton.OnPressed += _ =>
        {
            SendMessage(new AbductorLockBuiMsg());

            armorLocked = !armorLocked;

            if (!armorLocked)
                _window.LockArmorButton.Text = Loc.GetString("abductors-ui-lock-armor");
            else
                _window.LockArmorButton.Text = Loc.GetString("abductors-ui-unlock-armor");
        };

        foreach (var itemPrototype in _protoManager.EnumeratePrototypes<AbductorListingPrototype>())
            AddShopItem(itemPrototype.Name, itemPrototype.Cost, itemPrototype.ProductEntity);
    }

    private void AddShopItem(string itemName, int price, EntProtoId productEntity)
    {
        if (_window == null)
            return;

        var nameLabel = new Label
        {
            Text = Loc.GetString(itemName),
        };

        var priceLabel = new Label
        {
            Text = Loc.GetString($"abductor-shop-element-price", ("price", price)),
        };

        var buyButton = new Button
        {
            Text = Loc.GetString("abductor-shop-buy-button"),
            HorizontalExpand = true,
        };

        buyButton.OnPressed += _ =>
        {
            if (balance >= price)
                balance -= price;

            _window.BalanceLabel.SetMessage(Loc.GetString($"abductor-shop-element-balance", ("balance", balance)));

            SendMessage(new AbductorItemBuyedBuiMsg()
            {
                Item = productEntity,
                Price = price,
            });
        };

        _window.ShopItems.AddChild(nameLabel);
        _window.ShopItems.AddChild(priceLabel);
        _window.ShopItems.AddChild(buyButton);
    }

    private void RefreshUI()
    {
        if (_window == null || State is not AbductorConsoleBuiState state)
            return;

        // teleportTab
        _window.TargetLabel.Children.Clear();

        var padMsg = new FormattedMessage();
        padMsg.AddMarkupOrThrow(state.AlienPadFound ? Loc.GetString("abductor-pad-connected") : Loc.GetString("abductor-pad-not-connected"));
        _window.PadLabel.SetMessage(padMsg);

        var dispencerMsg = new FormattedMessage();
        dispencerMsg.AddMarkupOrThrow(state.DispencerFound ? Loc.GetString("abductor-dispencer-connected") : Loc.GetString("abductor-dispencer-not-connected"));
        _window.DispencerLabel.SetMessage(dispencerMsg);

        var msg = new FormattedMessage();
        msg.AddMarkupOrThrow(state.Target == null ? Loc.GetString("abductor-target-none") : Loc.GetString($"abductor-target-detected", ("state", state.TargetName)));
        _window.TeleportButton.Disabled = state.Target == null || !state.AlienPadFound;
        _window.TeleportButton.OnPressed += _ =>
        {
            SendMessage(new AbductorAttractBuiMsg());
            Close();
        };
        _window.TargetLabel.SetMessage(msg, new Type[1] { typeof(ColorTag) });

        // experiment tab

        var experimentatorMsg = new FormattedMessage();
        experimentatorMsg.AddMarkupOrThrow(state.AlienPadFound ? Loc.GetString("abductor-experimentator-connected") : Loc.GetString($"abductor-experimentator-not-connected"));
        _window.ExperimentatorLabel.SetMessage(experimentatorMsg);

        var victimMsg = new FormattedMessage();
        victimMsg.AddMarkupOrThrow(state.VictimName == null ? Loc.GetString("abductor-victim-none") : Loc.GetString($"abductor-victim-detected", ("victim", state.VictimName)));
        _window.VictimLabel.SetMessage(victimMsg);

        _window.CompleteExperimentButton.Disabled = state.VictimName == null;
        _window.CompleteExperimentButton.OnPressed += _ =>
        {
            SendMessage(new AbductorCompleteExperimentBuiMsg());
            Close();
        };

        // armor tab
        armorLocked = state.ArmorLocked;

        if (!armorLocked)
            _window.LockArmorButton.Text = Loc.GetString("abductors-ui-lock-armor");
        else
            _window.LockArmorButton.Text = Loc.GetString("abductors-ui-unlock-armor");

        armorDisabled = state.ArmorFound;

        armorMode = state.CurrentArmorMode;
        _window.AppearancePanel.Visible = armorMode == AbductorArmorModeType.Stealth;
        var names = state.AvailableAppearances.Count == 0
            ? Loc.GetString("abductor-gizmo-no-saved-appearances")
            : "\n" + string.Join("\n", state.AvailableAppearances);
        var listMessage = new FormattedMessage();
        listMessage.AddText(Loc.GetString("abductor-gizmo-available-appearances", ("names", names)));
        _window.AppearanceListLabel.SetMessage(listMessage);
        var selectedMessage = new FormattedMessage();
        selectedMessage.AddText(Loc.GetString("abductor-gizmo-selected-appearance",
            ("name", state.SelectedAppearance ?? Loc.GetString("abductor-gizmo-no-selection"))));
        _window.SelectedAppearanceLabel.SetMessage(selectedMessage);
        _window.SelectAppearanceButton.Disabled = state.AvailableAppearances.Count == 0;

        if (armorMode == AbductorArmorModeType.Combat)
        {
            _window.CombatModeButton.Disabled = true;
            _window.StealthModeButton.Disabled = false;
        }
        else
        {
            _window.CombatModeButton.Disabled = false;
            _window.StealthModeButton.Disabled = true;
        }

        UpdateDisabledPanel(armorDisabled);

        // shop tab

        if (state.CurrentBalance != null)
            balance = state.CurrentBalance.Value;

        _window.BalanceLabel.SetMessage(Loc.GetString($"abductor-shop-element-balance", ("balance", balance)));
    }

    private void UpdateDisabledPanel(bool disable)
    {
        if (_window == null)
            return;

        if (disable || !_window.ArmorControlTab.Visible)
        {
            _window.DisabledPanel.Visible = false;
            _window.DisabledPanel.MouseFilter = MouseFilterMode.Ignore;
            return;
        }

        _window.DisabledPanel.Visible = true;
        if (_window.DisabledLabel.GetMessage() is null)
        {
            var text = new FormattedMessage();
            text.AddMarkupOrThrow(Loc.GetString("abductor-need-plug-in"));
            _window.DisabledLabel.SetMessage(text);
        }

        _window.DisabledPanel.MouseFilter = MouseFilterMode.Stop;
    }

    private void View(ViewType type)
    {
        if (_window == null)
            return;

        _window.TeleportTabButton.Parent!.Margin = new Thickness(0, 0, 0, 10);

        _window.TeleportTabButton.Disabled = type == ViewType.Teleport;
        _window.ExperimentTabButton.Disabled = type == ViewType.Experiment;
        _window.ArmorControlTabButton.Disabled = type == ViewType.ArmorControl;
        _window.ShopTabButton.Disabled = type == ViewType.Shop;
        _window.TeleportTab.Visible = type == ViewType.Teleport;
        _window.ExperimentTab.Visible = type == ViewType.Experiment;
        _window.ArmorControlTab.Visible = type == ViewType.ArmorControl;
        _window.ShopTab.Visible = type == ViewType.Shop;

        UpdateDisabledPanel(armorDisabled);
    }

    private enum ViewType
    {
        Teleport,
        Experiment,
        ArmorControl,
        Shop
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
            _window?.Dispose();
    }
}
