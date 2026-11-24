using UnityEngine;

/// <summary>
/// Symbole de chaque couleur pour les joueurs daltoniens : triangle, rond, croix, carré.
/// Enfant de son slot, il suit rotations et permutations.
/// </summary>
public static class PadSymbols
{
    private const float Radius = 0.27f;
    private const float Stroke = 0.045f;
    private const float FarCenter = 20f;

    public static void Attach(Transform slot, int index, int sortingOrder, float depth)
    {
        if (slot.Find("Symbole") != null) return;

        Transform root = new GameObject("Symbole").transform;
        root.SetParent(slot, false);
        root.localPosition = new Vector3(0f, 0f, depth);
        // Annule l'orientation du slot : symbole droit quand la roue est au repos
        root.localRotation = Quaternion.Euler(0f, 0f, 90f * index);

        switch (index)
        {
            case 0: Polygon(root, 3, 90f, Radius * 1.15f, sortingOrder); break;
            case 1: Polygon(root, 40, 0f, Radius, sortingOrder); break;
            case 2:
                Bar(root, 45f, sortingOrder);
                Bar(root, -45f, sortingOrder);
                break;
            default: Polygon(root, 4, 45f, Radius * 1.15f, sortingOrder); break;
        }
    }

    private static void Polygon(Transform root, int sides, float start, float radius, int order)
    {
        NeonArcMesh arc = NeonArcMesh.Create("Trait", root, radius - Stroke, radius + Stroke, start, 360f, order, default, 0.05f);
        arc.segments = sides;
        arc.Rebuild();
        Style(arc);
    }

    private static void Bar(Transform root, float angle, int order)
    {
        // Portion d'un très grand cercle : un segment presque droit
        float sweep = Radius * 2.2f / FarCenter * Mathf.Rad2Deg;
        NeonArcMesh arc = NeonArcMesh.Create("Trait", root, FarCenter - Stroke, FarCenter + Stroke, 90f - sweep * 0.5f, sweep, order, new Vector2(0f, -FarCenter), 0.05f);
        arc.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        Style(arc);
    }

    private static void Style(NeonArcMesh arc)
    {
        arc.SetStyle(1f, 0.5f);
        arc.SetVisual(Color.white, 0f, 0.9f);
        arc.SetAlpha(0.85f);
    }
}
