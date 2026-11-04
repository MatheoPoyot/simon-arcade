using UnityEngine;

/// <summary>
/// Fabrique de systèmes de particules néon (étincelles, poussière lumineuse) :
/// shader SimonArcade/NeonParticle, aucun asset de texture nécessaire.
/// </summary>
public static class NeonParticles
{
    public static Material CreateMaterial(float intensity)
    {
        Shader shader = Resources.Load<Shader>("SimonArcade/NeonParticle");
        if (shader == null) shader = Shader.Find("SimonArcade/NeonParticle");
        Material mat = new Material(shader) { name = "NeonParticle (runtime)" };
        mat.SetFloat("_Intensity", intensity);
        return mat;
    }

    /// <summary>
    /// Système vide prêt à être piloté par Emit() ou par son module d'émission
    /// </summary>
    public static ParticleSystem CreateSystem(string name, Transform parent, float intensity, int sortingOrder, int maxParticles)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.maxParticles = maxParticles;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 0f;

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;

        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = CreateMaterial(intensity);
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortingOrder = sortingOrder;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        return ps;
    }
}
