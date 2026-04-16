// Raises the per-character current-order cap from vanilla's 3 to Plugin.MaxCurrentOrders.
//
// Vanilla stores the cap as a compile-time const (CharacterInfo.MaxCurrentOrders = 3),
// which the compiler inlines as literal `3` at every call site. We can't change that
// value at runtime, so we have to intercept the already-compiled code.
//
// Strategy:
//   1. Postfix CharacterInfo.HighestManualOrderPriority (a property getter) to return
//      the new value. Covers all call sites that use the property at runtime.
//   2. Transpile CrewManager.AddCurrentOrderIcon and AddPreviousOrderIcon to swap
//      the inlined `ldc.i4.3` IL opcodes with our new value. These methods are the
//      only places in CrewManager that use the inlined MaxCurrentOrders (verified
//      against vanilla source: lines 1032, 1037, 1094, 1108, 1118).
using System.Collections.Generic;
using System.Reflection.Emit;
using Barotrauma;
using HarmonyLib;

namespace RescueAndMassOrder
{
    [HarmonyPatch(typeof(CharacterInfo), nameof(CharacterInfo.HighestManualOrderPriority), MethodType.Getter)]
    public static class HighestManualOrderPriorityPatch
    {
        static void Postfix(ref int __result)
        {
            __result = Plugin.MaxCurrentOrders;
        }
    }

    [HarmonyPatch(typeof(CrewManager), "AddCurrentOrderIcon")]
    public static class AddCurrentOrderIconTranspiler
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => MaxOrdersTranspilerShared.ReplaceThree(instructions);
    }

    [HarmonyPatch(typeof(CrewManager), "AddPreviousOrderIcon")]
    public static class AddPreviousOrderIconTranspiler
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => MaxOrdersTranspilerShared.ReplaceThree(instructions);
    }

    internal static class MaxOrdersTranspilerShared
    {
        public static IEnumerable<CodeInstruction> ReplaceThree(IEnumerable<CodeInstruction> instructions)
        {
            int newValue = Plugin.MaxCurrentOrders;
            foreach (var inst in instructions)
            {
                // Ldc_I4_3 is the short-form opcode for "push integer 3 onto the stack".
                // That's what the C# compiler emits for every inlined reference to the
                // const CharacterInfo.MaxCurrentOrders. Any other literal 3 in these two
                // methods would show up the same way, but inspection of vanilla source
                // confirms these methods have no unrelated int-3 literals - only the
                // five MaxCurrentOrders references.
                if (inst.opcode == OpCodes.Ldc_I4_3)
                {
                    yield return new CodeInstruction(OpCodes.Ldc_I4, newValue);
                }
                else
                {
                    yield return inst;
                }
            }
        }
    }
}
