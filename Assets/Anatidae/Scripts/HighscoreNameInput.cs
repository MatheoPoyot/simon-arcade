/*
 Vous n'aurez pas besoin de modifier cette classe ! Elle est utilisée pour la saisie du highscore par le joueur à la fin de la partie.
 La méthode ShowHighscoreInput() et HideHighscoreInput() permettent d'afficher et de cacher l'interface.
 Les animations sont dans Anatidae/Animations.
*/

using TMPro;
using UnityEngine;
using System.Text.RegularExpressions;
using System.Collections;

namespace Anatidae {
    public class HighscoreNameInput : MonoBehaviour
    {
        [SerializeField] RectTransform letterCaroussel;
        [SerializeField] TMP_Text scoreText;
        [SerializeField] TMP_Text inputName;
        Animator animator;
        CanvasGroup panelGroup;
        UnityEngine.UI.Image panelImage;
        char[] alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789♥_  ".ToCharArray();
        char[] playerName = new char[3];
        private int carousselLetterIndex = 0;
        private int nameLetterIndex = 0;
        private bool blockInput = false;
        private bool submitted = false;
        private int highscore = 0;

        // Lettres déjà choisies, puis un tiret par lettre manquante (celui à remplir est plus lumineux)
        string FormatName()
        {
            var text = new System.Text.StringBuilder();
            for (int i = 0; i < playerName.Length; i++)
            {
                if (i > 0) text.Append(' ');
                if (i < nameLetterIndex) text.Append(playerName[i]);
                else text.Append(i == nameLetterIndex ? "<color=#FFD926>_</color>" : "<color=#FFFFFF55>_</color>");
            }
            return text.ToString();
        }

        void Start()
        {
            inputName.text = FormatName();
            animator = GetComponent<Animator>();
        }

        public void ShowHighscoreInput(int highscore)
        {
            gameObject.SetActive(true);
            // Remise à zéro à chaque affichage (l'ancienne comparaison de tableaux n'était jamais vraie)
            playerName = new char[3];
            nameLetterIndex = 0;
            carousselLetterIndex = 0;
            blockInput = false;
            submitted = false;
            inputName.text = FormatName();
            this.highscore = highscore;
            scoreText.text = highscore.ToString("D6");
            // Le cadre et les lettres suivent le fondu du panneau, animé par Anatidae
            Transform panel = transform.Find("Panel");
            panelGroup = panel.GetComponent<CanvasGroup>();
            panelImage = panel.GetComponent<UnityEngine.UI.Image>();
        }

        public void FadeoutHighscoreInput()
        {
            animator.SetTrigger("Fadeout");
        }

        public void DisableHighscoreInput()
        {
            HighscoreManager.DisableHighscoreInput();
        }

        const float repeatTime = .1f;
        float lastKeyInputTime = 0f;
        bool neutralInput;
        bool inputLeft;
        bool inputRight;

        void LateUpdate()
        {
            if (panelGroup != null) panelGroup.alpha = panelImage.color.a;
        }

        void Update()
        {
            letterCaroussel.anchoredPosition = Vector2.Lerp(letterCaroussel.anchoredPosition, new Vector2(-carousselLetterIndex * 140, 0), Time.deltaTime * 10);

            // Score envoyé, l'écran se ferme : un nouvel appui ne doit pas le renvoyer
            if (submitted) return;

            float horizontal = Input.GetAxisRaw("P1_Horizontal");
            neutralInput = horizontal > -.9f && horizontal < .9f;

            if ((horizontal < -.9f && neutralInput) || (horizontal > .9f && neutralInput) || lastKeyInputTime + repeatTime < Time.time) {
                neutralInput = false;
                inputLeft = horizontal < -.9f;
                inputRight = horizontal > .9f;
            }

            // Clavier de test : flèches (branchées sur P2 dans l'InputManager Anatidae) et Q en AZERTY, une lettre par appui
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.Q)) inputLeft = true;
            if (Input.GetKeyDown(KeyCode.RightArrow)) inputRight = true;

            if (inputLeft)
            {
                if (blockInput && carousselLetterIndex == alphabet.Length - 2) return;
                carousselLetterIndex = (carousselLetterIndex - 1 + alphabet.Length) % alphabet.Length;
                if (carousselLetterIndex == alphabet.Length - 1) letterCaroussel.anchoredPosition = new Vector2(alphabet.Length * -140, 0); // Wrap
                inputLeft = false;
                lastKeyInputTime = Time.time;
                if (ArcadeAudioSynthesizer.Instance != null) ArcadeAudioSynthesizer.Instance.PlayLetterMove();
            }
            else if (inputRight)
            {
                if (blockInput && carousselLetterIndex == alphabet.Length - 1) return;
                carousselLetterIndex = (carousselLetterIndex + 1) % alphabet.Length;
                if (carousselLetterIndex == 0) letterCaroussel.anchoredPosition = new Vector2(140, 0); // Wrap
                inputRight = false;
                lastKeyInputTime = Time.time;
                if (ArcadeAudioSynthesizer.Instance != null) ArcadeAudioSynthesizer.Instance.PlayLetterMove();
            }
            else if (Input.GetButtonDown("P1_B1") || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                if (carousselLetterIndex == alphabet.Length - 2) { // Submit
                    submitted = true;
                    if (ArcadeAudioSynthesizer.Instance != null) ArcadeAudioSynthesizer.Instance.PlayNameSubmit();
                    HighscoreManager.PlayerName = Regex.Replace(new string(playerName), @"\0", "_");
                    StartCoroutine(SetHighscore(HighscoreManager.PlayerName, highscore));
                    return;
                }

                if (carousselLetterIndex == alphabet.Length - 1) { // Backspace
                    if (nameLetterIndex == 0) return;
                    nameLetterIndex -= 1;
                    playerName[nameLetterIndex] = '\0';
                    inputName.text = FormatName();
                    blockInput = false;
                    return;
                }

                // Letter
                if (!blockInput)
                {
                    playerName[nameLetterIndex] = alphabet[carousselLetterIndex];
                    nameLetterIndex += 1;
                    if (ArcadeAudioSynthesizer.Instance != null) ArcadeAudioSynthesizer.Instance.PlayLetterConfirm();
                    if (nameLetterIndex == playerName.Length) {
                        blockInput = true;
                        carousselLetterIndex = alphabet.Length - 2; // Put to end char
                    }
                }

                inputName.text = FormatName();
            }
        }

        IEnumerator SetHighscore(string name, int score)
        {
            yield return HighscoreManager.SetHighscore(name, score);
            Debug.Log("HighscoreNameInput : Highscore envoyé !");
            FadeoutHighscoreInput();
        }
    }
}
