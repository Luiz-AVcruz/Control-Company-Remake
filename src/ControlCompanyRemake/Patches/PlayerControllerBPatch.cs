using ControlCompanyRemake.Core;
using GameNetcodeStuff;
using HarmonyLib;

namespace ControlCompanyRemake.Patches;

[HarmonyPatch(typeof(PlayerControllerB))]
internal class PlayerControllerBPatch
{
	[HarmonyPatch("PlayerLookInput")]
	[HarmonyPrefix]
	private static bool PlayerLookInputPrefix()
	{
		if (ControlCenter.Instance != null)
		{
			return ControlCenter.Instance.CurrentMode == ControlCenter.Mode.HOST;
		}
		return true;
	}

	[HarmonyPatch("CanUseItem")]
	[HarmonyPrefix]
	private static bool CanUseItemPrefix(ref bool __result)
	{
		// A walkie-talkie ignores isTypingChat, so a monster's left click would open the host's mic.
		if (ControlCenter.Instance == null || ControlCenter.Instance.CurrentMode == ControlCenter.Mode.HOST)
		{
			return true;
		}
		__result = false;
		return false;
	}
}
