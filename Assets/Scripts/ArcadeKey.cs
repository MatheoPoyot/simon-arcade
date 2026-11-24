using UnityEngine;

/// <summary>
/// Clé partagée avec le serveur du site, lue dans Resources/SimonArcade/arcade-key.txt (exclu de git).
/// Vide si le fichier n'existe pas : le serveur l'accepte seulement s'il n'a pas de clé lui-même.
/// </summary>
public static class ArcadeKey
{
    public static string Value
    {
        get
        {
            TextAsset file = Resources.Load<TextAsset>("SimonArcade/arcade-key");
            return file != null ? file.text.Trim() : "";
        }
    }
}
