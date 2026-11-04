using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Fond Cyber-Arcade Synthwave procédural :
/// - Crée une texture de grille néon subtile avec dégradé sombre
/// - Défilement fluide de la grille pour donner de la vie à l'arrière-plan
/// - S'adapte à toute résolution et fonctionne en WebGL et Standalone sans asset externe
/// </summary>
[ExecuteAlways]
public class RetroGridBackground : MonoBehaviour
{
    [Header("Paramètres d'ambiance")]
    [SerializeField] private Color topColor = new Color(0.02f, 0.03f, 0.08f, 1f);     // Bleu nuit cosmique très sombre
    [SerializeField] private Color bottomColor = new Color(0.06f, 0.02f, 0.12f, 1f);  // Violet sombre néon
    [SerializeField] private Color gridColor = new Color(0.0f, 0.85f, 1.0f, 0.12f);    // Cyan néon subtil
    [SerializeField] private float scrollSpeed = 0.04f;

    private RawImage rawImage;
    private Texture2D proceduralTexture;
    private Rect uvRect = new Rect(0, 0, 1, 1);

    private void Awake()
    {
        rawImage = GetComponent<RawImage>();
        if (rawImage == null)
        {
            rawImage = gameObject.AddComponent<RawImage>();
        }

        GenerateGridTexture();
        rawImage.texture = proceduralTexture;
    }

    private void GenerateGridTexture()
    {
        const int size = 128;
        proceduralTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        proceduralTexture.wrapMode = TextureWrapMode.Repeat;
        proceduralTexture.filterMode = FilterMode.Bilinear;

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            Color baseCol = Color.Lerp(bottomColor, topColor, v);

            for (int x = 0; x < size; x++)
            {
                int index = y * size + x;
                bool isGridLine = (x == 0 || x == size - 1 || y == 0 || y == size - 1);
                pixels[index] = isGridLine ? Color.Lerp(baseCol, gridColor, gridColor.a) : baseCol;
            }
        }

        proceduralTexture.SetPixels(pixels);
        proceduralTexture.Apply();
    }

    private void Update()
    {
        if (rawImage != null)
        {
            uvRect.y += scrollSpeed * Time.deltaTime;
            uvRect.width = 16f;  // Répétition horizontale
            uvRect.height = 9f;  // Répétition verticale
            rawImage.uvRect = uvRect;
        }
    }

    private void OnDestroy()
    {
        if (proceduralTexture != null)
        {
            Destroy(proceduralTexture);
        }
    }
}
