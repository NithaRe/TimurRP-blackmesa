using System.Linq;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._BlackM.CharacterDescription;

public readonly record struct AppearanceDescriptionText(string Face, string General, string Additional);

public sealed class AppearanceDescriptionSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MarkingManager _markings = default!;

    public const int MaximumTextLength = 500;
    private static readonly ProtoId<AppearanceDescriptionPrototype> Descriptions = "HumanAppearance";

    public AppearanceDescriptionText Describe(HumanoidCharacterProfile profile) => Describe(
        profile.Appearance.SkinColor, profile.Appearance.Markings,
        profile.Appearance.HairStyleId, profile.AutomaticAppearance, profile.FlavorText, profile.GeneralDescription);

    public AppearanceDescriptionText Describe(Color skin, IEnumerable<Marking> markings,
        string fallbackHair, bool automatic, string customFace, string customGeneral,
        Func<HumanoidVisualLayers, bool>? visible = null, bool faceVisible = true, bool bodyVisible = true)
    {
        _prototypes.TryIndex(Descriptions, out var metadata);
        var face = new List<string>();
        var additional = new List<string>();
        var hair = fallbackHair;
        foreach (var marking in markings)
        {
            if (!marking.Visible || !_prototypes.TryIndex<MarkingPrototype>(marking.MarkingId, out var prototype) ||
                visible != null && !visible(prototype.BodyPart))
                continue;
            if (prototype.MarkingCategory == MarkingCategories.Hair)
            {
                hair = marking.MarkingId;
                continue;
            }
            if (prototype.MarkingCategory is MarkingCategories.Underwear or MarkingCategories.Undershirt or MarkingCategories.Overlay)
                continue;
            if (marking.MarkingId == HairStyles.DefaultFacialHairStyle.Id)
                continue;

            var name = _markings.GetLocalizedName(marking.MarkingId);
            var extra = metadata?.AdditionalMarkings.Contains(marking.MarkingId) == true;
            if (IsFaceLayer(prototype.BodyPart) && !extra)
            {
                if (faceVisible)
                    face.Add(name);
            }
            else if (!IsFaceLayer(prototype.BodyPart) || faceVisible)
                additional.Add(name);
        }

        if (faceVisible)
        {
            if (automatic)
            {
                face.Insert(0, SkinDescription(skin));
                if (visible == null || visible(HumanoidVisualLayers.Hair))
                    face.Insert(1, HairDescription(hair, metadata));
            }
            else
                face.Clear();

            var custom = SanitizeText(customFace);
            if (custom.Length > 0)
                face.Add(custom);
        }

        return new AppearanceDescriptionText(faceVisible ? string.Join("; ", face.Distinct()) : "",
            bodyVisible ? SanitizeText(customGeneral) : "",
            string.Join("; ", additional.Distinct()));
    }

    public static string SanitizeText(string text, int maximumLength = MaximumTextLength)
    {
        var plain = FormattedMessage.RemoveMarkupPermissive(text).Trim();
        return plain.Length > maximumLength ? plain[..maximumLength] : plain;
    }

    public static bool IsFaceLayer(HumanoidVisualLayers layer) => layer is HumanoidVisualLayers.Head or
        HumanoidVisualLayers.HeadTop or HumanoidVisualLayers.HeadSide or HumanoidVisualLayers.Face or
        HumanoidVisualLayers.Eyes or HumanoidVisualLayers.Snout or HumanoidVisualLayers.FacialHair;

    private string HairDescription(string id, AppearanceDescriptionPrototype? metadata)
    {
        if (id == HairStyles.DefaultHairStyle.Id)
            return Loc.GetString("appearance-hair-shaved");
        if (metadata != null)
        {
            foreach (var (length, styles) in metadata.HairLengths)
            {
                if (styles.Contains(id))
                    return Loc.GetString("appearance-hair-" + length.ToString().ToLowerInvariant());
            }
        }
        return Loc.GetString("appearance-hair-style", ("style", _markings.GetLocalizedName(id)));
    }

    private string SkinDescription(Color skin)
    {
        var tone = SkinColor.HumanSkinToneFromColor(skin);
        var key = tone switch
        {
            < 20 => "very-light",
            < 40 => "light",
            < 60 => "medium",
            < 80 => "dark",
            _ => "very-dark",
        };
        return Loc.GetString("appearance-skin-" + key);
    }
}
