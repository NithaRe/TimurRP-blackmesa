using System.Linq;
using Content.Shared._BlackM.CharacterDescription;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.CCVar;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Inventory;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Server.Humanoid;

public sealed partial class HumanoidAppearanceSystem
{
    [Dependency] private AppearanceDescriptionSystem _description = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IConfigurationManager _config = default!;

    protected override void OnExamined(EntityUid uid, HumanoidAppearanceComponent appearance, ExaminedEvent args)
    {
        if (!_config.GetCVar(CCVars.FlavorText))
        {
            base.OnExamined(uid, appearance, args);
            return;
        }

        if (!args.IsInDetailsRange)
            return;
        Entity<HumanoidAppearanceComponent> ent = (uid, appearance);
        var description = CompOrNull<CharacterDescriptionComponent>(ent);

        var identity = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(ent, identity);
        var hasBody = HasComp<BodyComponent>(ent);
        var faceVisible = identity.TotalCoverage != IdentityBlockerCoverage.FULL &&
                          IsVisible(ent, appearance, HumanoidVisualLayers.Head) &&
                          (!hasBody || _body.GetBodyChildrenOfType(ent, BodyPartType.Head).Any());
        var skin = appearance.CustomBaseLayers.TryGetValue(HumanoidVisualLayers.Head, out var head)
            ? head.Color ?? appearance.SkinColor : appearance.SkinColor;
        var text = _description.Describe(skin,
            appearance.MarkingSet.GetForwardEnumerator(), HairStyles.DefaultHairStyle.Id,
            description?.Automatic ?? true, description?.Face ?? "", description?.General ?? "",
            layer => IsVisible(ent, appearance, layer), faceVisible, bodyVisible: !WearsSealedSuit(ent));

        var additional = text.Additional.Length > 0 ? new List<string> { text.Additional } : new List<string>();
        if (hasBody)
        {
            AddMissing(BodyPartSymmetry.Left, HumanoidVisualLayers.LArm, HumanoidVisualLayers.LHand,
                HumanoidVisualLayers.LLeg, HumanoidVisualLayers.LFoot);
            AddMissing(BodyPartSymmetry.Right, HumanoidVisualLayers.RArm, HumanoidVisualLayers.RHand,
                HumanoidVisualLayers.RLeg, HumanoidVisualLayers.RFoot);
        }

        var message = new FormattedMessage();
        AddDescription("appearance-face-label", text.Face);
        AddDescription("appearance-general-label", text.General);
        AddDescription("appearance-additional-label", string.Join("; ", additional));
        if (message.Nodes.Count > 0)
            args.PushMessage(message);

        void AddDescription(string label, string descriptionText)
        {
            if (descriptionText.Length == 0)
                return;

            if (message.Nodes.Count > 0)
            {
                message.PushNewline();
                message.PushNewline();
            }

            message.PushColor(Color.LightSkyBlue);
            message.AddText(Loc.GetString(label));
            message.Pop();
            message.AddText(" ");
            message.AddText(descriptionText);
        }

        void AddMissing(BodyPartSymmetry side, HumanoidVisualLayers arm, HumanoidVisualLayers hand,
            HumanoidVisualLayers leg, HumanoidVisualLayers foot)
        {
            var sideName = side.ToString().ToLowerInvariant();
            Check(BodyPartType.Arm, arm, BodyPartType.Hand, hand);
            Check(BodyPartType.Leg, leg, BodyPartType.Foot, foot);

            void Check(BodyPartType parent, HumanoidVisualLayers parentLayer, BodyPartType child, HumanoidVisualLayers childLayer)
            {
                var missingParent = !_body.GetBodyChildrenOfType(ent, parent, symmetry: side).Any();
                var type = missingParent ? parent : child;
                var layer = missingParent ? parentLayer : childLayer;
                if (IsVisible(ent, appearance, layer, includeMissing: true) &&
                    (missingParent || !_body.GetBodyChildrenOfType(ent, child, symmetry: side).Any()))
                    additional.Add(Loc.GetString($"appearance-missing-{sideName}-{type.ToString().ToLowerInvariant()}"));
            }
        }
    }

    private bool IsVisible(EntityUid uid, HumanoidAppearanceComponent appearance, HumanoidVisualLayers layer, bool includeMissing = false)
    {
        if ((!includeMissing && appearance.PermanentlyHidden.Contains(layer)) ||
            (appearance.HiddenLayers.TryGetValue(layer, out var hidden) && hidden != SlotFlags.NONE))
            return false;

        // Sprite base layers remain present beneath uniforms; their visibility map alone is not clothing coverage.
        return layer switch
        {
            HumanoidVisualLayers.Chest or HumanoidVisualLayers.Groin or
            HumanoidVisualLayers.LArm or HumanoidVisualLayers.RArm or
            HumanoidVisualLayers.LLeg or HumanoidVisualLayers.RLeg => !Wearing("jumpsuit") && !Wearing("outerClothing"),
            HumanoidVisualLayers.LHand or HumanoidVisualLayers.RHand => !Wearing("gloves") && !WearsSealedSuit(uid),
            HumanoidVisualLayers.LFoot or HumanoidVisualLayers.RFoot => !Wearing("shoes") && !WearsSealedSuit(uid),
            _ => true,
        };

        bool Wearing(string slot) => _inventory.TryGetSlotEntity(uid, slot, out _);
    }

    private bool WearsSealedSuit(EntityUid uid) => _inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) &&
        HasComp<Content.Server.Atmos.Components.PressureProtectionComponent>(suit);
}
