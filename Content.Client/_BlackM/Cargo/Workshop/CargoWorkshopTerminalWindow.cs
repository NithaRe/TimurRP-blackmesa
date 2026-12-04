using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Shared._BlackM.Cargo.Workshop;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Cargo.Workshop;

public sealed class CargoWorkshopTerminalWindow : WorkshopWindow
{
    private readonly Label _balance = new() { FontColorOverride = Amber };
    private readonly Label _refresh = new() { ClipText = true, HorizontalExpand = true, FontColorOverride = Muted };
    private readonly BoxContainer _body = new() { SeparationOverride = 16, HorizontalExpand = true };
    private readonly BoxContainer _main = VBox(10);
    private readonly BoxContainer _catalog = new() { SeparationOverride = 16, HorizontalExpand = true };
    private readonly BoxContainer _sidebar = VBox(8);
    private readonly BoxContainer _catalogList = VBox(6);
    private readonly BoxContainer _details = VBox(8);
    private readonly BoxContainer _workshop = VBox(8);
    private readonly TextureRect _image = Preview();
    private readonly RichTextLabel _name = new() { HorizontalExpand = true };
    private readonly WorkshopTextList _facts = new();
    private readonly WorkshopRows _entries;
    private readonly WorkshopRows _orders;
    private readonly WorkshopRows _machines;
    private readonly WorkshopTextList _deliveries = new();
    private readonly Button _accept = Command("workshop-ui-accept");
    private readonly Button _cancel = Command("workshop-ui-cancel-contract");
    private readonly Button _purchase = Command("workshop-ui-purchase");
    private readonly BoxContainer _purchaseControls = VBox(6);
    private readonly SpinBox _quantity = new() { SetWidth = 112 };
    private readonly RichTextLabel _purchaseTotal = new() { HorizontalExpand = true };
    private int _purchaseMaximum;
    private readonly LineEdit _search = new() { HorizontalExpand = true, PlaceHolder = Loc.GetString("workshop-ui-search") };
    private readonly Button[] _tabs = new Button[3];
    private readonly GridContainer _tabGrid = new() { Columns = 3, HSeparationOverride = 4, VSeparationOverride = 4, HorizontalExpand = true };
    private WorkshopTerminalState? _state;
    private string? _selectedContract;
    private string? _selectedSupply;
    private string? _selectedRecipe;
    private readonly List<CargoWorkshopRecipePrototype> _recipeCatalog;
    private int _view;

    public CargoWorkshopTerminalWindow()
    {
        Title = Loc.GetString("workshop-ui-terminal-title");
        SetSize = new Vector2(1080, 700);
        _recipeCatalog = Prototypes.EnumeratePrototypes<CargoWorkshopRecipePrototype>()
            .OrderBy(recipe => Loc.GetString(recipe.Name), StringComparer.CurrentCultureIgnoreCase).ToList();
        _entries = new WorkshopRows(this);
        _orders = new WorkshopRows(this);
        _machines = new WorkshopRows(this);
        AddHeading("workshop-ui-heading", _balance);
        var keys = new[] { "contracts", "supplies", "workshop" };
        for (var i = 0; i < _tabs.Length; i++)
        {
            var view = i;
            var tab = new Button { Text = Loc.GetString("workshop-ui-" + keys[i]), ToggleMode = true, HorizontalExpand = true };
            tab.OnPressed += _ => ShowView(view);
            _tabGrid.AddChild(tab);
            _tabs[i] = tab;
        }
        Root.AddChild(_tabGrid);
        _catalogList.AddChild(_search);
        _catalogList.AddChild(Scroll(_entries, 300));
        _catalog.AddChild(_catalogList);
        _details.AddChild(_image);
        _details.AddChild(_name);
        _details.AddChild(Rule());
        _details.AddChild(_facts);
        _details.AddChild(_accept);
        _details.AddChild(_cancel);
        var quantityRow = new BoxContainer { SeparationOverride = 8 };
        quantityRow.AddChild(Caption("workshop-ui-quantity"));
        quantityRow.AddChild(_quantity);
        _purchaseControls.AddChild(quantityRow);
        _purchaseControls.AddChild(_purchaseTotal);
        _purchaseControls.AddChild(_purchase);
        _details.AddChild(_purchaseControls);
        _quantity.InitDefaultButtons();
        _quantity.IsValid = amount => amount >= 0 && amount <= Math.Max(1, _purchaseMaximum);
        _quantity.Value = 1;
        _quantity.ToolTip = Loc.GetString("workshop-ui-quantity-tooltip");
        // Keep an empty keyboard draft editable, but never submit the previous numeric value for it.
        _quantity.LineEditControl.IsValid = text => text.Length == 0 || int.TryParse(text, out var amount) && amount >= 0;
        _quantity.ValueChanged += _ => RefreshPurchase();
        _quantity.LineEditControl.OnTextChanged += _ => RefreshPurchase();
        _catalog.AddChild(_details);
        _main.AddChild(_catalog);
        _workshop.AddChild(Caption("workshop-ui-machines"));
        _workshop.AddChild(_machines);
        _main.AddChild(_workshop);
        _body.AddChild(_main);
        _sidebar.AddChild(Caption("workshop-ui-active-orders"));
        _sidebar.AddChild(Scroll(_orders, 240));
        _sidebar.AddChild(Rule());
        _sidebar.AddChild(Caption("workshop-ui-deliveries"));
        _sidebar.AddChild(_deliveries);
        _body.AddChild(_sidebar);
        Root.AddChild(Scroll(_body));
        Root.AddChild(Rule());
        Root.AddChild(_refresh);
        _entries.Selected += key =>
        {
            if (_view == 0)
                _selectedContract = key;
            else if (_view == 1)
                _selectedSupply = key;
            else
                _selectedRecipe = key;
            RefreshCatalog();
        };
        _orders.Selected += key =>
        {
            _selectedContract = key;
            _search.Text = "";
            ShowView(0);
        };
        _search.OnTextChanged += _ => RefreshCatalog();
        _accept.OnPressed += _ =>
        {
            if (SelectedContract() is { CanAccept: true, Active: false } contract)
                Send(WorkshopCommand.AcceptContract, contract.Id);
        };
        _cancel.OnPressed += _ =>
        {
            if (SelectedContract() is { Active: true } contract)
                Send(WorkshopCommand.CancelContract, contract.Number.ToString(CultureInfo.InvariantCulture));
        };
        _purchase.OnPressed += _ =>
        {
            RefreshPurchase();
            if (!_purchase.Disabled && _selectedSupply != null)
                Send(WorkshopCommand.Purchase, _selectedSupply, int.Parse(_quantity.LineEditControl.Text, CultureInfo.InvariantCulture));
        };
        ShowView(0);
        OnOpen += UpdateLayout;
    }

    public void UpdateState(WorkshopTerminalState state)
    {
        _state = state;
        _balance.Text = Loc.GetString("workshop-ui-balance", ("amount", state.Balance));
        _refresh.Text = Loc.GetString("workshop-ui-refresh", ("seconds", state.RefreshSeconds));
        _orders.Update(state.Contracts.Where(c => c.Active).Select(c => new WorkshopRowData(
            ContractKey(c), c.Name, ContractSummary(c), c.ProductProtoId)), _selectedContract);
        _deliveries.Update(state.Deliveries);
        _machines.Update(state.Machines.Select(m => new WorkshopRowData(m.Entity.ToString(), m.Name,
            Loc.GetString("workshop-ui-machine-summary", ("status", m.Status), ("progress", (int) (Math.Clamp(m.Progress, 0, 1) * 100)),
                ("input", m.InputCount), ("output", m.OutputCount)) + (m.Recipe.Length > 0 ? "\n" + m.Recipe : ""), Enabled: false)));
        RefreshCatalog();
    }

    private void ShowView(int view)
    {
        _view = view;
        for (var i = 0; i < _tabs.Length; i++)
            _tabs[i].Pressed = i == view;
        _workshop.Visible = view == 2;
        RefreshCatalog();
    }

    private WorkshopContractEntry? SelectedContract() => _state?.Contracts.Find(c => ContractKey(c) == _selectedContract);

    private bool Matches(string name) => name.Contains(_search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase);

    private void RefreshCatalog()
    {
        if (_state == null)
            return;
        _accept.Visible = _view == 0;
        _cancel.Visible = _view == 0;
        _purchase.Visible = _view == 1;
        _purchaseControls.Visible = _view == 1;
        _accept.Disabled = _cancel.Disabled = _purchase.Disabled = true;
        if (_view == 2)
        {
            if (!_recipeCatalog.Any(r => r.ID == _selectedRecipe))
                _selectedRecipe = _recipeCatalog.FirstOrDefault()?.ID;
            _entries.Update(_recipeCatalog.Where(r => Matches(Loc.GetString(r.Name))).Select(r => new WorkshopRowData(
                r.ID, Loc.GetString(r.Name), MachineName(r.Machine),
                r.Outputs.Count > 0 ? Prototypes.Index(r.Outputs.First().Key).Entity.Id : "")), _selectedRecipe);
            var recipe = _recipeCatalog.Find(r => r.ID == _selectedRecipe);
            if (recipe == null)
            {
                ClearSelection();
                return;
            }
            _image.Texture = Icon(recipe.Outputs.Count > 0 ? Prototypes.Index(recipe.Outputs.First().Key).Entity.Id : "");
            Message(_name, Loc.GetString(recipe.Name));
            var facts = new List<string>
            {
                MachineName(recipe.Machine),
                Loc.GetString("workshop-ui-seconds", ("seconds", recipe.Duration.TotalSeconds)),
                Loc.GetString("workshop-ui-recipe-inputs"),
            };
            foreach (var (id, amount) in recipe.Inputs)
                facts.Add(CommodityAmount(id.Id, amount));
            facts.Add(Loc.GetString("workshop-ui-yield"));
            foreach (var (id, amount) in recipe.Outputs)
                facts.Add(CommodityAmount(id.Id, amount));
            if (recipe.OwnedOnly)
                facts.Add(Loc.GetString("workshop-ui-owned-only"));
            _facts.Update(facts);
            return;
        }
        if (_view == 0)
        {
            if (SelectedContract() == null)
                _selectedContract = _state.Contracts.Count > 0 ? ContractKey(_state.Contracts[0]) : null;
            _entries.Update(_state.Contracts.Where(c => Matches(c.Name)).Select(c => new WorkshopRowData(
                ContractKey(c), c.Name, c.Active ? ContractSummary(c) : Loc.GetString("workshop-ui-offer-summary",
                    ("quantity", c.Requested), ("price", c.UnitPrice)), c.ProductProtoId)), _selectedContract);
            var contract = SelectedContract();
            if (contract == null)
            {
                ClearSelection();
                return;
            }
            _image.Texture = Icon(contract.ProductProtoId);
            Message(_name, contract.Name);
            var facts = new List<string>
            {
                Loc.GetString("workshop-ui-required-product", ("name", contract.ProductName), ("amount", contract.Requested)),
                Loc.GetString("workshop-ui-contract-price", ("unit", contract.UnitPrice), ("total", (long) contract.UnitPrice * contract.Requested)),
                Loc.GetString(contract.Consigned ? "workshop-ui-consigned" : "workshop-ui-owned"),
            };
            if (contract.Active)
                facts.Add(ContractSummary(contract));
            if (Prototypes.TryIndex<CargoWorkshopContractPrototype>(contract.Id, out var prototype) && prototype.Supplied.Count > 0)
            {
                facts.Add(Loc.GetString("workshop-ui-supplied"));
                foreach (var (id, amount) in prototype.Supplied)
                {
                    var commodity = Prototypes.Index(id);
                    var name = Prototypes.Index(commodity.Entity).Name;
                    facts.Add(Loc.GetString("workshop-ui-item-amount", ("name", name), ("amount", amount)));
                }
            }
            _facts.Update(facts);
            _accept.Disabled = contract.Active || !contract.CanAccept;
            _cancel.Disabled = !contract.Active;
            _orders.Update(_state.Contracts.Where(c => c.Active).Select(c => new WorkshopRowData(
                ContractKey(c), c.Name, ContractSummary(c), c.ProductProtoId)), _selectedContract);
        }
        else
        {
            if (!_state.Supplies.Any(s => s.Id == _selectedSupply))
                _selectedSupply = _state.Supplies.FirstOrDefault()?.Id;
            _entries.Update(_state.Supplies.Where(s => Matches(s.Name)).Select(s => new WorkshopRowData(s.Id, s.Name,
                Loc.GetString("workshop-ui-stock-price", ("stock", s.Stock), ("price", s.Price)), s.ProtoId)), _selectedSupply);
            var supply = _state.Supplies.Find(s => s.Id == _selectedSupply);
            if (supply == null)
            {
                RefreshPurchase();
                ClearSelection();
                return;
            }
            _image.Texture = Icon(supply.ProtoId);
            Message(_name, supply.Name);
            var facts = new List<string> { Loc.GetString("workshop-ui-stock-price", ("stock", supply.Stock), ("price", supply.Price)) };
            if (supply.Yield.Count > 0)
            {
                facts.Add(Loc.GetString("workshop-ui-yield"));
                facts.AddRange(supply.Yield.Select(item => Loc.GetString("workshop-ui-item-amount", ("name", item.Name), ("amount", item.Amount))));
            }
            _facts.Update(facts);
            RefreshPurchase();
        }
    }

    private void RefreshPurchase()
    {
        var supply = _state?.Supplies.Find(s => s.Id == _selectedSupply);
        var maximum = supply?.MaximumOrder ?? 0;
        if (_purchaseMaximum != maximum)
        {
            _purchaseMaximum = maximum;
            if (!_quantity.LineEditControl.HasKeyboardFocus())
                _quantity.OverrideValue(Math.Clamp(_quantity.Value, 1, Math.Max(1, maximum)));
        }
        _quantity.SetButtonDisabled(supply == null || supply.Stock <= 0);
        _quantity.LineEditDisabled = supply == null;
        var valid = int.TryParse(_quantity.LineEditControl.Text, out var draft) && draft >= 1 && draft <= maximum;
        _purchase.Disabled = !valid || supply == null || draft > supply.Stock ||
                             (long) supply.Price * draft > Math.Max(0, _state!.Balance);
        Message(_purchaseTotal, valid && supply != null
            ? Loc.GetString("workshop-ui-purchase-total", ("amount", (long) supply.Price * draft))
            : Loc.GetString("workshop-ui-purchase-total-unavailable"));
    }

    private void ClearSelection()
    {
        _image.Texture = null;
        Message(_name, Loc.GetString("workshop-ui-no-selection"));
        _facts.Update(Array.Empty<string>());
    }

    private static string MachineName(WorkshopMachineKind kind) => Loc.GetString("workshop-ui-kind-" + kind.ToString().ToLowerInvariant());

    private string CommodityAmount(string id, int amount)
    {
        var commodity = Prototypes.Index<CargoWorkshopCommodityPrototype>(id);
        return Loc.GetString("workshop-ui-item-amount", ("name", Prototypes.Index(commodity.Entity).Name), ("amount", amount));
    }

    protected override void Resized()
    {
        base.Resized();
        UpdateLayout();
    }

    private void UpdateLayout()
    {
        if (_body == null)
            return;
        _tabGrid.Columns = 3;
        var wide = Size.X >= 940;
        _body.Orientation = wide ? BoxContainer.LayoutOrientation.Horizontal : BoxContainer.LayoutOrientation.Vertical;
        _sidebar.SetWidth = wide ? 260 : float.NaN;
        var split = Size.X >= 720;
        _catalog.Orientation = split ? BoxContainer.LayoutOrientation.Horizontal : BoxContainer.LayoutOrientation.Vertical;
        _catalogList.SetWidth = split ? 230 : float.NaN;
    }
}
