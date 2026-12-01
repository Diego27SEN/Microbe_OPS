using System.Collections;
using MicrobeOps.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum DiceOutcome { None, Single, Double, Missile, Relocate }

// Solo el dado. Ponlo en un GameObject de la escena y asigna los campos en el Inspector.
public class DiceController : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI diceResultValue;
    [SerializeField] private Button rollButton;

    // Apagado: esa cara cuenta como disparo de 1 casilla.
    [SerializeField] private bool relocateEnabled = true;  // Reubicar un organismo

    public int RemainingShots { get; private set; }
    public bool HasRolled { get; private set; }
    public DiceOutcome CurrentOutcome { get; private set; } = DiceOutcome.None;

    // true cuando el disparo actual revienta un bloque 2x2
    public bool IsAreaShot => CurrentOutcome == DiceOutcome.Missile;
    public bool CanShoot => HasRolled && RemainingShots > 0;

    // Se dispara justo después de tirar el dado
    public event System.Action<DiceOutcome> OnRolled;

    private bool locked; // true durante el turno de la IA: el jugador no puede tirar
    private Coroutine presentation;
    private Vector3 resultScale;
    private Color resultColor;
    public bool IsPresenting => presentation != null;

    // Modo online: el dado NO se tira aquí. El botón solo pide la tirada al servidor
    // (RollRequested) y el resultado llega después con ApplyServerRoll.
    public bool OnlineMode;
    public event System.Action RollRequested;

    private void Start()
    {
        if (rollButton != null) rollButton.onClick.AddListener(OnRollButtonPressed);
        if (diceResultValue != null)
        {
            resultScale = diceResultValue.rectTransform.localScale;
            resultColor = diceResultValue.color;
        }
        UpdateUI();
    }

    public void SetLocked(bool value)
    {
        locked = value;
        UpdateUI();
    }

    private void OnRollButtonPressed()
    {
        if (locked) return;
        if (OnlineMode) { RollRequested?.Invoke(); return; }
        RollDice();
    }

    // Resultado del dado decidido por el servidor.
    public void ApplyServerRoll(DiceOutcome outcome, int shots, bool animate)
    {
        bool newRoll = !HasRolled;
        HasRolled = true;
        CurrentOutcome = outcome;
        RemainingShots = shots;
        if (newRoll && animate) PresentRoll();
        UpdateUI();
    }

    public void SetRemainingShots(int shots)
    {
        RemainingShots = shots;
        UpdateUI();
    }

    public const int Faces = Dice.Faces;

    // T1: la regla vive una sola vez en Core.Dice. Aquí solo se adapta al enum de la vista.
    public static DiceOutcome OutcomeFromFace(int face, bool relocateEnabled) =>
        ToOutcome(Dice.FromFace(face, relocateEnabled));

    private static DiceOutcome ToOutcome(DiceResult result)
    {
        switch (result)
        {
            case DiceResult.Single: return DiceOutcome.Single;
            case DiceResult.Double: return DiceOutcome.Double;
            case DiceResult.Missile: return DiceOutcome.Missile;
            case DiceResult.Relocate: return DiceOutcome.Relocate;
            default: return DiceOutcome.None;
        }
    }

    public void RollDice()
    {
        if (HasRolled) return; // una tirada por turno

        HasRolled = true;
        int face = Random.Range(1, Faces + 1);
        var result = Dice.FromFace(face, relocateEnabled);
        CurrentOutcome = ToOutcome(result);
        RemainingShots = Dice.ShotsFor(result);
        Debug.Log($"Dado: {face} -> {CurrentOutcome}");

        PresentRoll();
        UpdateUI();
        OnRolled?.Invoke(CurrentOutcome);
    }

    // Llámalo cada vez que el jugador dispara de verdad
    public void RegisterShot()
    {
        if (RemainingShots <= 0) return;
        RemainingShots--;
        UpdateUI();
    }

    // Llámalo al terminar el turno para poder volver a tirar
    public void ResetDice()
    {
        if (presentation != null)
        {
            StopCoroutine(presentation);
            presentation = null;
            RestoreResultStyle();
        }
        HasRolled = false;
        RemainingShots = 0;
        CurrentOutcome = DiceOutcome.None;
        UpdateUI();
    }

    private void UpdateUI(bool showResult = false)
    {
        if (rollButton != null) rollButton.interactable = !HasRolled && !locked;
        if (diceResultValue == null || (IsPresenting && !showResult)) return;

        if (!HasRolled) { diceResultValue.text = ""; return; }

        switch (CurrentOutcome)
        {
            case DiceOutcome.Relocate: diceResultValue.text = "Mover"; break;
            case DiceOutcome.Missile: diceResultValue.text = RemainingShots > 0 ? "Misil 2×2" : ""; break;
            default:
                diceResultValue.text = RemainingShots == 1 ? "1 tiro" : RemainingShots == 2 ? "2 tiros" : "";
                break;
        }
    }

    private void PresentRoll()
    {
        SoundManager.Play(SoundManager.Cue.Roll);
        if (diceResultValue != null) presentation = StartCoroutine(AnimateResult());
    }

    private IEnumerator AnimateResult()
    {
        var rect = diceResultValue.rectTransform;
        var highlight = new Color(0.44f, 1f, 0.88f, resultColor.a);
        int frame = 0;
        foreach (float interval in new[] { 0.035f, 0.04f, 0.05f, 0.065f, 0.085f, 0.105f })
        {
            diceResultValue.text = (1 + (frame * 5 + 2) % Faces).ToString();
            diceResultValue.color = highlight;
            rect.localScale = resultScale * (1.11f + 0.12f * Mathf.Sin(frame * 1.3f));
            frame++;
            yield return new WaitForSecondsRealtime(interval);
        }

        UpdateUI(showResult: true);
        SoundManager.Play(SoundManager.Cue.Result);
        for (float time = 0f; time < 0.25f; time += Time.unscaledDeltaTime)
        {
            float progress = Mathf.SmoothStep(0f, 1f, time / 0.25f);
            rect.localScale = resultScale * Mathf.Lerp(1.38f, 1f, progress);
            diceResultValue.color = Color.Lerp(highlight, resultColor, progress);
            yield return null;
        }
        RestoreResultStyle();
        presentation = null;
    }

    private void RestoreResultStyle()
    {
        diceResultValue.rectTransform.localScale = resultScale;
        diceResultValue.color = resultColor;
    }
}
