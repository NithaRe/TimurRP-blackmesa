using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Shared._BlackM.Cargo.Workshop;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._BlackM.Cargo.Workshop;

public sealed class CargoWorkshopMachineWindow : WorkshopWindow
{
    private readonly Label _power = new() { ClipText = true };
    private readonly Label _status = new() { HorizontalExpand = true, ClipText = true };
    private readonly Label _percent = new() { SetWidth = 56, Align = Label.AlignMode.Right };
    private readonly ProgressBar _progress = Progress();
    private readonly BoxContainer _body = new() { HorizontalExpand = true, SeparationOverride = 20 };
    private readonly BoxContainer _result = VBox(10);
    private readonly BoxContainer _operations = VBox(8);
    private readonly BoxContainer _recipeSection = VBox(6);
    private readonly BoxContainer _contractSection = VBox(6);
    private readonly BoxContainer _filterSection = VBox(6);
    private readonly BoxContainer _requirementsSection = VBox(6);
    private readonly BoxContainer _yieldSection = VBox(6);
    private readonly TextureRect _image = Preview();
    private readonly RichTextLabel _name = new() { HorizontalExpand = true };
    private readonly WorkshopTextList _facts = new();
    private readonly Label _packingMode = new() { HorizontalExpand = true, ClipText = true, Visible = false };
    private readonly WorkshopRows _recipes;
    private readonly WorkshopRows _contracts;
    private readonly WorkshopRows _filters;
    private readonly WorkshopRows _requirements;
    private readonly WorkshopRows _yield;
    private readonly WorkshopRows _inputs;
    private readonly WorkshopRows _outputs;
    private readonly Label _inputCount = new() { ClipText = true, HorizontalExpand = true };
    private readonly Label _outputCount = new() { ClipText = true, HorizontalExpand = true };
    private readonly Button _run = Command("workshop-ui-enable");
    private readonly Button _cancel = Command("workshop-ui-cancel-job");
    private readonly Button _pack = Command("workshop-ui-pack");
    private readonly Button _ejectInput;
    private readonly Button _ejectOutput;
    private readonly RichTextLabel _routing = new() { HorizontalExpand = true };
    private WorkshopMachineState? _state;
    private string? _selectedContract;

    public CargoWorkshopMachineWindow()
    {
        Title = Loc.GetString("workshop-ui-machine-title");
        SetSize = new Vector2(820, 730);
        _recipes = new WorkshopRows(this);
        _contracts = new WorkshopRows(this);
        _filters = new WorkshopRows(this);
        _requirements = new WorkshopRows(this);
        _yield = new WorkshopRows(this);
        _inputs = new WorkshopRows(this);
        _outputs = new WorkshopRows(this);
        _ejectInput = EjectButton("workshop-ui-eject-input");
        _ejectOutput = EjectButton("workshop-ui-eject-output");
        AddHeading("workshop-ui-machine-heading", _power);
        var telemetry = new BoxContainer { SeparationOverride = 8 };
        telemetry.AddChild(_status);
        telemetry.AddChild(_percent);
        Root.AddChild(telemetry);
        Root.AddChild(_progress);
        _result.AddChild(_image);
        _result.AddChild(_name);
        _result.AddChild(_facts);
        _result.AddChild(_packingMode);
        _result.AddChild(_pack);
        _body.AddChild(_result);
        AddSection(_recipeSection, "workshop-ui-recipes", Scroll(_recipes, 150));
        AddSection(_contractSection, "workshop-ui-active-orders", Scroll(_contracts, 190));
        AddSection(_filterSection, "workshop-ui-filter", Scroll(_filters, 190));
        _filterSection.AddChild(_routing);
        AddSection(_requirementsSection, "workshop-ui-requirements", _requirements);
        AddSection(_yieldSection, "workshop-ui-yield", _yield);
        AddInventory(_inputCount, _ejectInput, _inputs);
        AddInventory(_outputCount, _ejectOutput, _outputs);
        _body.AddChild(_operations);
        Root.AddChild(Scroll(_body));
        Root.AddChild(Rule());
        var controls = new BoxContainer { SeparationOverride = 8 };
        controls.AddChild(_run);
        controls.AddChild(_cancel);
        Root.AddChild(controls);
        _recipes.Selected += id =>
        {
            if (_state is { Powered: true, Working: false } && _state.Recipes.Any(r => r.Id == id))
                Send(WorkshopCommand.SelectRecipe, id);
        };
        _contracts.Selected += key =>
        {
            _selectedContract = key;
            RefreshSelection();
        };
        _filters.Selected += id =>
        {
            if (_state is { Kind: WorkshopMachineKind.Sorter, Powered: true } && (id.Length == 0 || _state.Commodities.Any(c => c.Id == id)))
                Send(WorkshopCommand.SetFilter, id);
        };
        _run.OnPressed += _ =>
        {
            if (_state != null)
                Send(WorkshopCommand.Toggle);
        };
        _cancel.OnPressed += _ => Send(WorkshopCommand.CancelJob);
        _ejectInput.OnPressed += _ => Send(WorkshopCommand.EjectInput);
        _ejectOutput.OnPressed += _ => Send(WorkshopCommand.EjectOutput);
        _pack.OnPressed += _ =>
        {
            if (SelectedContract() is { } contract)
                Send(WorkshopCommand.Pack, contract.Number.ToString(CultureInfo.InvariantCulture));
        };
        _pack.Visible = false;
        OnOpen += UpdateLayout;
    }

    private void AddSection(BoxContainer section, string key, Robust.Client.UserInterface.Control content)
    {
        section.AddChild(Caption(key));
        section.AddChild(content);
        _operations.AddChild(section);
    }

    private void AddInventory(Label count, Button eject, WorkshopRows rows)
    {
        _operations.AddChild(Rule());
        var heading = new BoxContainer { SeparationOverride = 8 };
        heading.AddChild(count);
        heading.AddChild(eject);
        _operations.AddChild(heading);
        _operations.AddChild(Scroll(rows, 114));
    }

    public void UpdateState(WorkshopMachineState state)
    {
        _state = state;
        Title = state.Name;
        _power.Text = Loc.GetString(state.Powered ? "workshop-ui-powered" : "workshop-ui-no-power");
        _power.FontColorOverride = state.Powered ? Green : Red;
        _status.Text = state.Status;
        _status.ToolTip = state.Status;
        _status.FontColorOverride = !state.Powered ? Red : state.Working ? Amber : Green;
        _progress.Value = Math.Clamp(state.Progress, 0, 1);
        _percent.Text = Loc.GetString("workshop-ui-progress", ("percent", (int) (_progress.Value * 100)));
        _recipeSection.Visible = state.Kind is not (WorkshopMachineKind.Packer or WorkshopMachineKind.Sorter or WorkshopMachineKind.Buffer);
        _contractSection.Visible = state.Kind == WorkshopMachineKind.Packer;
        _filterSection.Visible = state.Kind == WorkshopMachineKind.Sorter;
        _pack.Visible = _contractSection.Visible;
        _packingMode.Visible = _contractSection.Visible;
        _packingMode.Text = Loc.GetString(state.Enabled ? "workshop-ui-packer-auto-on" : "workshop-ui-packer-auto-off");
        _packingMode.FontColorOverride = state.Enabled ? Green : Muted;
        _packingMode.ToolTip = Loc.GetString("workshop-ui-packer-toggle-tooltip", ("batch", CargoWorkshopLimits.AutomaticShipmentBatch));
        _recipes.Update(state.Recipes.Select(r => new WorkshopRowData(r.Id, r.Name,
            Loc.GetString("workshop-ui-process-summary", ("machine", r.Machine), ("seconds", r.Seconds)),
            r.Outputs.FirstOrDefault()?.ProtoId ?? "", state.Powered && !state.Working)), state.RecipeId);
        _filters.Update(new[] { new WorkshopRowData("", Loc.GetString("workshop-ui-no-filter"), Enabled: state.Powered) }.Concat(
            state.Commodities.Select(c => new WorkshopRowData(c.Id, c.Name, Proto: c.ProtoId, Enabled: state.Powered))), state.FilterId);
        // The server routes matching goods to the side; unfiltered goods continue straight.
        Message(_routing, Loc.GetString("workshop-ui-routing"));
        _inputCount.Text = Loc.GetString("workshop-ui-input-capacity", ("count", state.Inputs.Count), ("capacity", state.InputCapacity));
        _outputCount.Text = Loc.GetString("workshop-ui-output-capacity", ("count", state.Outputs.Count), ("capacity", state.OutputCapacity));
        _inputs.Update(state.Inputs.Select((item, index) => InventoryRow(item, index)));
        _outputs.Update(state.Outputs.Select((item, index) => InventoryRow(item, index)));
        _ejectInput.Disabled = !state.Powered || state.Inputs.Count == 0 || state.Working;
        _ejectOutput.Disabled = !state.Powered || state.Outputs.Count == 0;
        _run.ToggleMode = true;
        _run.Pressed = state.Enabled;
        _run.Text = Loc.GetString(state.Enabled ? "workshop-ui-enabled" : "workshop-ui-enable");
        _run.ToolTip = state.Kind == WorkshopMachineKind.Packer
            ? Loc.GetString("workshop-ui-packer-toggle-tooltip", ("batch", CargoWorkshopLimits.AutomaticShipmentBatch))
            : Loc.GetString("workshop-ui-toggle");
        _pack.ToolTip = Loc.GetString("workshop-ui-pack-manual-tooltip");
        _run.Disabled = !state.Powered;
        _cancel.Disabled = !state.Powered || !state.Working;
        RefreshSelection();
    }

    private static WorkshopRowData InventoryRow(WorkshopItemEntry item, int index) => new(
        index.ToString(CultureInfo.InvariantCulture), item.Name,
        item.Consignment > 0
            ? Loc.GetString("workshop-ui-consignment-amount", ("amount", item.Amount), ("number", item.Consignment))
            : Loc.GetString("workshop-ui-amount", ("amount", item.Amount)), item.ProtoId, false);

    private WorkshopContractEntry? SelectedContract() => _state?.Contracts.Find(c => c.Active && ContractKey(c) == _selectedContract);

    private void RefreshSelection()
    {
        if (_state == null)
            return;
        var state = _state;
        _requirementsSection.Visible = _yieldSection.Visible = false;
        _pack.Disabled = true;
        if (state.Kind == WorkshopMachineKind.Packer)
        {
            if (SelectedContract() == null)
                _selectedContract = state.Contracts.FirstOrDefault(c => c.Active) is { } first ? ContractKey(first) : null;
            _contracts.Update(state.Contracts.Where(c => c.Active).Select(c => new WorkshopRowData(
                ContractKey(c), c.Name, ContractSummary(c), c.ProductProtoId)), _selectedContract);
            var contract = SelectedContract();
            var stored = contract == null ? 0 : state.Inputs.Where(item => item.ProtoId == contract.ProductProtoId &&
                item.Consignment == (contract.Consigned ? contract.Number : 0)).Sum(item => item.Amount);
            _image.Texture = contract == null ? null : Icon(contract.ProductProtoId);
            Message(_name, contract?.ProductName ?? Loc.GetString("workshop-ui-no-contract"));
            _facts.Update(contract == null ? Array.Empty<string>() : new[]
            {
                contract.Name, ContractSummary(contract),
                Loc.GetString("workshop-ui-required-product", ("name", contract.ProductName), ("amount", Math.Max(0, contract.Requested - contract.Delivered - contract.Reserved))),
                Loc.GetString("workshop-ui-pack-stored", ("amount", stored)),
                Loc.GetString("workshop-ui-packer-batch", ("batch", CargoWorkshopLimits.AutomaticShipmentBatch)),
                Loc.GetString(contract.Consigned ? "workshop-ui-consigned" : "workshop-ui-owned"),
            });
            _pack.Disabled = !state.Powered || state.Working || stored <= 0 || contract == null ||
                state.Outputs.Count >= state.OutputCapacity || contract.Requested <= contract.Delivered + contract.Reserved;
            return;
        }
        if (state.Kind == WorkshopMachineKind.Sorter)
        {
            var filter = state.Commodities.Find(c => c.Id == state.FilterId);
            _image.Texture = filter == null ? null : Icon(filter.ProtoId);
            Message(_name, filter?.Name ?? Loc.GetString("workshop-ui-no-filter"));
            _facts.Update(new[] { Loc.GetString("workshop-ui-routing") });
            return;
        }
        if (state.Kind == WorkshopMachineKind.Buffer)
        {
            var item = state.Outputs.FirstOrDefault() ?? state.Inputs.FirstOrDefault();
            _image.Texture = item == null ? null : Icon(item.ProtoId);
            Message(_name, item?.Name ?? Loc.GetString("workshop-ui-buffer-empty"));
            _facts.Update(new[] { _inputCount.Text ?? "", _outputCount.Text ?? "" });
            return;
        }
        var recipe = state.Recipes.Find(r => r.Id == state.RecipeId);
        _image.Texture = Icon(recipe?.Outputs.FirstOrDefault()?.ProtoId ?? "");
        Message(_name, recipe?.Name ?? Loc.GetString("workshop-ui-no-recipe"));
        _facts.Update(recipe == null ? Array.Empty<string>() : new[]
        {
            recipe.Machine,
            Loc.GetString("workshop-ui-seconds", ("seconds", recipe.Seconds)),
            Loc.GetString(recipe.Available ? "workshop-ui-recipe-ready" : "workshop-ui-recipe-unavailable"),
        });
        _requirementsSection.Visible = _yieldSection.Visible = recipe != null;
        if (recipe == null)
            return;
        _requirements.Update(recipe.Inputs.Select((item, index) => new WorkshopRowData(index.ToString(CultureInfo.InvariantCulture), item.Name,
            Loc.GetString("workshop-ui-required-stored", ("required", item.Required), ("stored", item.Amount)), item.ProtoId, false, item.Amount < item.Required)));
        _yield.Update(recipe.Outputs.Select((item, index) => new WorkshopRowData(index.ToString(CultureInfo.InvariantCulture), item.Name,
            Loc.GetString("workshop-ui-amount", ("amount", item.Amount)), item.ProtoId, false)));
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
        var wide = Size.X >= 640;
        _body.Orientation = wide ? BoxContainer.LayoutOrientation.Horizontal : BoxContainer.LayoutOrientation.Vertical;
        _result.SetWidth = wide ? 208 : float.NaN;
    }
}
