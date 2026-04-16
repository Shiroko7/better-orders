using System.Collections.Generic;
using Barotrauma;
using HarmonyLib;

namespace RescueAndMassOrder
{
    // Gates bots' use of scarce/high-tier medical items by the target's current HP.
    // Vanilla has no "save for emergencies" concept - it just picks the highest-suitability
    // item it has. Here we postfix CharacterHealth.GetSuitableTreatments and, when a bot is
    // the chooser, zero out suitabilities for restricted items if the target is healthier
    // than the per-item threshold. Player-initiated treatment (health UI, right-click auto
    // treat) is untouched because those calls have user == Character.Controlled (not a bot)
    // or user == null.
    [HarmonyPatch(typeof(CharacterHealth), nameof(CharacterHealth.GetSuitableTreatments))]
    public static class SmartMedicationPatch
    {
        // Item internal identifier => max target HealthPercentage at which a bot may use it.
        // Above the threshold, the item scores 0 for this target and another item wins.
        // Edit freely; the strings are the identifiers from Content/Items/Medical/medical.xml.
        public static readonly Dictionary<string, float> RestrictedItems = new()
        {
            { "antidama2",      20f }, // Fentanyl
            { "antidama1",      50f }, // Morphine
            { "antibleeding3",  60f }, // Antibiotic Glue
            { "antibloodloss2", 40f }, // Blood Pack
            { "antibloodloss1", 75f }, // Saline
            { "antipsychosis",  70f }, // Haloperidol
        };

        static void Postfix(
            CharacterHealth __instance,
            Dictionary<Identifier, float> treatmentSuitability,
            Character user)
        {
            if (user == null || !user.IsBot) return;
            if (treatmentSuitability == null || treatmentSuitability.Count == 0) return;

            var target = __instance?.Character;
            if (target == null) return;

            float hp = target.HealthPercentage;

            foreach (var kv in RestrictedItems)
            {
                if (hp <= kv.Value) continue;
                var id = kv.Key.ToIdentifier();
                if (treatmentSuitability.ContainsKey(id))
                {
                    treatmentSuitability[id] = 0f;
                }
            }
        }
    }
}
