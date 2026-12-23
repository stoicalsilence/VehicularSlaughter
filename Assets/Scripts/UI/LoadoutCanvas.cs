using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class LoadoutCanvas : MenuCanvas
{
    public SalvageMenuButton[] slots;
    public SalvageMenuButton previous, next, deploy, backKey, challenges;
    public TextMeshProUGUI heading, itemName, notes, position;
    public EquipmentPreview display;

    [Header("Standard runs")]
    public Slider difficulty;
    public TextMeshProUGUI difficultyLabel;
    [Tooltip("One name per slider stop, from 50% to 200% in steps of 25%.")]
    public string[] difficultyNames;
    public Image[] difficultyStops;
    public Color clearedStop, availableStop, lockedStop;
    [Header("Difficulty sounds")]
    public AudioClip tick1, tick2, maximumDifficultySound;
}
