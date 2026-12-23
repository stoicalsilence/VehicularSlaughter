using System.Collections.Generic;
using UnityEngine;

/// <summary>A snapshot taken when inspecting the live build or receiving the lethal hit.</summary>
internal sealed class RunReport
{
    internal sealed class Entry
    {
        internal readonly string Name, Description, Detail;
        internal readonly Sprite Art;
        internal readonly GameObject PreviewPrefab;
        internal readonly int Stacks;
        internal readonly ItemRarity Rarity;

        internal Entry(string name, string description, string detail, int stacks = 0, Sprite art = null, ItemRarity rarity = ItemRarity.Common, GameObject previewPrefab = null)
        {
            Name = name;
            Description = description;
            Detail = detail;
            Stacks = stacks;
            Rarity = rarity;
            Art = art;
            PreviewPrefab = previewPrefab;
        }
    }

    internal readonly RunStatSnapshot Stats;
    internal readonly float PreviewRotationSpeed;
    internal readonly List<Entry> Items = new List<Entry>();
    internal readonly List<Entry> Tarot = new List<Entry>();
    internal readonly float Elapsed, Duration;
    internal readonly long Kills;
    internal readonly bool Won;
    internal readonly long BalanceBefore;
    internal readonly int ChallengeBonus;
    internal readonly int KillTokenRate = VSTokens.KillRatePercent;
    internal readonly int BossTokens;
    internal long KillTokens => VSTokens.ForKills(Kills, KillTokenRate);
    internal long BalanceAfter => BalanceBefore + KillTokens + (BossTokens + ChallengeBonus);
    internal readonly int Level, TotalStacks;

    internal RunReport(PlayerHealth player, HordeManager horde)
    {
        Won = horde != null && horde.HasDefeatedBoss;
        BossTokens = Won ? VSTokens.VictoryBonus : 0;
        ChallengeBonus = Won ? horde.ChallengeBonus : 0;
        BalanceBefore = VSTokens.Balance - (BossTokens + ChallengeBonus);
        if (horde != null)
        {
            Elapsed = horde.ElapsedSeconds;
            Duration = horde.RunDurationSeconds;
            Kills = horde.TarotLethalKills;
            var director = horde.TarotDirector;
            if (director != null)
            {
                for (int i = 0; i < director.SelectedCardCount; i++)
                {
                    var card = director.GetSelectedCard(i);
                    if (card != null) Tarot.Add(new Entry(card.displayName, card.description, card.numeral, art: card.hudSprite));
                }
            }
        }
        var levels = player.GetComponent<PlayerLevelSystem>();
        Level = levels != null ? levels.TotalLevelsEarned + 1 : 0;
        var inventory = player.GetComponent<PlayerInventory>();
        Stats = new RunStatSnapshot(player.playerStats, levels, inventory != null ? inventory.CurrentCarStats : null,
            horde != null ? horde.StartingStats : null);
        if (inventory == null) return;
        PreviewRotationSpeed = inventory.PreviewRotationSpeed;
        foreach (var stack in inventory.OwnedItems)
        {
            if (stack == null || stack.definition == null || stack.stackCount <= 0) continue;
            var item = stack.definition;
            Items.Add(new Entry(item.displayName, item.description, item.rarity.ToString(), stack.stackCount, rarity: item.rarity, previewPrefab: item.previewPrefab));
            TotalStacks += stack.stackCount;
        }
    }

    internal static string Clock(float seconds)
    {
        int whole = Mathf.FloorToInt(Mathf.Max(0f, seconds));
        return (whole / 60).ToString("00") + ":" + (whole % 60).ToString("00");
    }
}
