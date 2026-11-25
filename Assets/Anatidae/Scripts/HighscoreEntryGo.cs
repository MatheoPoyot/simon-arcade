/*
 Logique pour l'affichage d'une entrée highscore pour le menu HighscoreUI.
*/

using UnityEngine;
using TMPro;

namespace Anatidae {
    public class HighscoreEntryGo : MonoBehaviour
    {
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text scoreText;

        public void SetData(HighscoreManager.HighscoreEntry entry)
        {
            NeonAnatidaeStyle.StyleText(nameText.transform, NeonTheme.Cyan);
            NeonAnatidaeStyle.StyleText(scoreText.transform, Color.white);
            nameText.text = entry.name;
            scoreText.text = entry.score.ToString();
        }

        public void SetScale(float scale)
        {
            nameText.fontSizeMax *= scale;
            scoreText.fontSizeMax *= scale;
        }
    }
}