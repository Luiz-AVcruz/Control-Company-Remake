using System;
using System.Collections.Generic;
using ControlCompanyRemake.Core.Enemy;
using ControlCompanyRemake.Core.Input;
using GameNetcodeStuff;
using UnityEngine;

namespace ControlCompanyRemake.Core.UI;

internal class UIManager : MonoBehaviour
{
	internal static readonly Color Accent = new Color(1f, 0.57f, 0.23f);
	private static readonly Color Panel = new Color(0.068f, 0.061f, 0.057f, 0.93f);
	private static readonly Color Band = new Color(0.135f, 0.118f, 0.105f, 0.96f);
	private static readonly Color Muted = new Color(0.79f, 0.76f, 0.72f);
	private static readonly Color KeyBackground = new Color(0.22f, 0.19f, 0.16f);
	private const float Width = 360;
	private const float Inset = 12;
	private const float Column = Width / 2 - Inset - 6;
	private const float Row = 26;
	private float left;
	private float y;
	private GUIStyle title;
	private GUIStyle text;
	private GUIStyle detail;
	private GUIStyle keyStyle;
	private GUIStyle mutedKey;
	private GUIStyle mode;
	private GUIStyle status;
	private GUIStyle note;
	private readonly GUIContent content = new GUIContent();

	public static UIManager Instance { get; private set; }

	private void Awake() => Instance = this;

	public void Render(SettingsMenu settings, Action hud)
	{
		if (title == null)
		{
			title = Label(20, Color.white, FontStyle.Bold);
			detail = Label(13, Muted);
			text = Label(14, Color.white);
			keyStyle = Label(13, Accent, FontStyle.Bold, TextAnchor.MiddleCenter);
			mutedKey = Label(13, Muted, FontStyle.Bold, TextAnchor.MiddleCenter);
			mode = Label(15, Panel, FontStyle.Bold);
			status = Label(13, Accent, FontStyle.Bold, TextAnchor.MiddleRight);
			note = Label(14, Accent);
			note.wordWrap = true;
		}
		float scale = Mathf.Clamp(Screen.height / 900f, 0.55f, 1.8f);
		if (!settings.IsOpen)
		{
			float limit = Mathf.Min(Screen.width / (Width + 32), Screen.height / 720f);
			scale = Mathf.Min(Mathf.Clamp(Screen.height / 960f, 0.84f, 2f), limit);
		}
		Matrix4x4 previous = GUI.matrix;
		GUI.matrix = previous * Matrix4x4.Scale(new Vector3(scale, scale, 1));
		try
		{
			if (settings.IsOpen)
			{
				settings.Render(Screen.width / scale, Screen.height / scale, title, detail);
			}
			else
			{
				left = Screen.width / scale - Width - 16;
				y = 20;
				hud();
			}
		}
		finally
		{
			GUI.matrix = previous;
		}
	}

	public void RenderNotHostLabel()
	{
		Header("PLAYER", "HOST ONLY");
		Message("Monster controls are available to the host.");
	}

	public void RenderHost(PlayerControllerB target, bool extended, bool alive)
	{
		Header("PLAYER", target == null ? "NO TARGET" : target.isInsideFactory ? "INTERIOR" : "EXTERIOR");
		if (target != null)
		{
			Heading(target.playerUsername, $"{PageKeys()}   Change target");
			Pair((InputKeys.HOST_GHOST_MODE_KEY.displayName, "Enter ghost"), CatalogToggle(extended));
		}
		else
		{
			Message("Waiting for a living player");
			Command(CatalogToggle(extended));
		}
		if (extended && alive)
		{
			Pair((InputKeys.HOST_TELEPORT_TO_SHIP_KEY.displayName, "Back to ship"),
				(InputKeys.HOST_TELEPORT_TO_ENTRANCE_KEY.displayName, "Teleport inside"));
		}
		Footer();
	}

	public void RenderGhost(string catalog, bool indoors, int page, int pages, IReadOnlyList<ControllableEnemy> enemies,
		string feedback, PlayerControllerB host, Func<ControllableEnemy, string> unavailable, bool extended)
	{
		string navigation = pages > 1 ? $"{PageKeys()}    PAGE  {page} / {pages}" : "ENEMY CATALOG";
		bool separateKeys = Measure(navigation, status) > Width - 148 - Inset;
		Header("GHOST", separateKeys ? $"PAGE  {page} / {pages}" : navigation);
		Heading(indoors ? "Spawn inside" : "Spawn outside", extended ? $"{catalog}  /  Extended" : catalog);
		if (enemies.Count == 0)
		{
			Message("No enemies in this catalog");
		}
		bool restricted = false;
		(string key, string label) pending = default;
		for (int i = 0; i < enemies.Count; i++)
		{
			ControllableEnemy enemy = enemies[i];
			string reason = unavailable(enemy);
			if (reason != null && reason != ControlCenter.NativeAreaOnly)
			{
				if (pending.label != null)
				{
					Command(pending);
					pending = default;
				}
				Heading(enemy.EnemyName, reason, detail);
				continue;
			}
			restricted |= reason != null;
			string key = reason == null ? InputKeys.GHOST_SPAWN_ENEMY_KEYS[i].displayName : null;
			if (pending.label == null)
			{
				pending = (key, enemy.EnemyName);
			}
			else
			{
				Pair(pending, (key, enemy.EnemyName));
				pending = default;
			}
		}
		if (pending.label != null)
		{
			Command(pending);
		}
		if (restricted)
		{
			Message("—  " + ControlCenter.NativeAreaOnly);
		}
		Divider();
		if (separateKeys)
		{
			Command((PageKeys(), "Change page"));
		}
		Pair((InputKeys.CATALOG_KEY.displayName, "Catalog"), CatalogToggle(extended));
		Pair((InputKeys.CONTROLLER_USE_KEY.displayName, "Open door"), (InputKeys.EXIT_KEY.displayName, "Back to player"));
		HostStatus(host, feedback);
	}

	public void RenderScrap(IReadOnlyList<Item> scraps, PlayerControllerB host)
	{
		Header("GHOST", "SCRAP");
		for (int i = 0; i < scraps.Count && i < InputKeys.GHOST_SPAWN_ENEMY_KEYS.Count; i++)
		{
			Command((InputKeys.GHOST_SPAWN_ENEMY_KEYS[i].displayName, scraps[i].itemName));
		}
		Command((InputKeys.EXIT_KEY.displayName, "Back to player"));
		HostStatus(host, null);
	}

	public void RenderMonster(EnemyController controller, string enemyName, bool crossArea, PlayerControllerB host, string feedback)
	{
		bool alive = controller.CanControlEnemy();
		bool manual = !controller.IsAIControlled;
		Header("MONSTER", !alive ? "DEAD" : manual ? "MANUAL" : "AI CONTROL");
		Heading(enemyName, crossArea ? "Manual only in this area" : "");
		if (alive && manual)
		{
			Skill(InputKeys.ENEMY_PRIMARY_SKILL_BUTTON?.shortDisplayName, controller.GetPrimarySkillName());
			Skill(InputKeys.ENEMY_SECONDARY_SKILL_BUTTON?.shortDisplayName, controller.GetSecondarySkillName());
			Command((InputKeys.LOCK_ENEMY_ROTATION_KEY.displayName, "Hold to lock rotation"));
		}
		if (alive && !crossArea)
		{
			Command((InputKeys.ENEMY_TOGGLE_AI_KEY.displayName, manual ? "Give control to AI" : "Take control"));
		}
		Pair((InputKeys.CONTROLLER_USE_KEY.displayName, "Open door"), (InputKeys.ENEMY_TOGGLE_LIGHT_KEY.displayName, "Toggle light"));
		Divider();
		Command((InputKeys.EXIT_KEY.displayName, alive && controller is EnemyAIController ? "Remove monster and return to ghost" : "Back to ghost"));
		if (!crossArea && InputKeys.CanUseShiftWithExit && controller is EnemyAIController { CanLeaveWithAI: true })
		{
			Command(($"Shift+{InputKeys.EXIT_KEY.displayName}", "Leave with AI"));
		}
		HostStatus(host, feedback);
	}

	private void Header(string name, string state)
	{
		Strip(34, Band);
		Fill(new Rect(left, y, 128, 34), Accent);
		Fill(new Rect(left + 131, y, 4, 34), Accent);
		Fill(new Rect(left + 138, y, 2, 34), Accent);
		// Small silhouettes stay readable without a custom font or external textures.
		float x = left + 11;
		Fill(new Rect(x, y + 11, 18, 12), Panel);
		if (name == "PLAYER")
		{
			Fill(new Rect(x + 3, y + 8, 12, 18), Panel);
			Fill(new Rect(x + 3, y + 13, 12, 5), Accent);
		}
		else
		{
			if (name == "GHOST")
			{
				Fill(new Rect(x + 3, y + 8, 12, 4), Panel);
				for (int i = 0; i < 3; i++)
				{
					Fill(new Rect(x + i * 7, y + 22, 4, 4), Panel);
				}
			}
			else
			{
				Fill(new Rect(x, y + 7, 4, 5), Panel);
				Fill(new Rect(x + 14, y + 7, 4, 5), Panel);
				Fill(new Rect(x + 4, y + 21, 10, 5), Panel);
			}
			Fill(new Rect(x + 4, y + 14, 3, 4), Accent);
			Fill(new Rect(x + 11, y + 14, 3, 4), Accent);
		}
		GUI.Label(new Rect(left + 38, y, 90, 34), name, mode);
		GUI.Label(new Rect(left + 148, y, Width - 148 - Inset, 34), state, status);
		y += 34;
		Space(6);
	}

	private void Heading(string name, string info, GUIStyle style = null)
	{
		float height = style == null ? 34 : Row;
		float infoWidth = Measure(info, detail);
		if (infoWidth > 0 && Measure(name, style ?? title) + infoWidth + 8 > Width - 2 * Inset)
		{
			Heading(name, "", style);
			Heading(info, "", detail);
			return;
		}
		Strip(height, Panel);
		GUI.Label(new Rect(left + Inset, y, Width - 2 * Inset - infoWidth - 8, height), name, style ?? title);
		if (infoWidth > 0)
		{
			GUI.Label(new Rect(left + Width - Inset - infoWidth, y, infoWidth, height), info, detail);
		}
		y += height;
	}

	private void Skill(string key, string name)
	{
		if (key != null && !string.IsNullOrWhiteSpace(name))
		{
			Command((key, name));
		}
	}

	private void Pair((string key, string label) first, (string key, string label) second, GUIStyle style = null)
	{
		style ??= text;
		if (KeyWidth(first.key) + 8 + Measure(first.label, style) > Column ||
			KeyWidth(second.key) + 8 + Measure(second.label, style) > Column)
		{
			Command(first, style);
			Command(second, style);
			return;
		}
		Strip(Row, Panel);
		Binding(left + Inset, Column, first, style);
		Binding(left + Width / 2 + 6, Column, second, style);
		y += Row;
	}

	private void Command((string key, string label) command, GUIStyle style = null)
	{
		Strip(Row, Panel);
		Binding(left + Inset, Width - 2 * Inset, command, style ?? text);
		y += Row;
	}

	private void Binding(float x, float width, (string key, string label) command, GUIStyle style)
	{
		float size = KeyWidth(command.key);
		var key = new Rect(x, y + 3, size, Row - 6);
		if (command.key != null)
		{
			Fill(key, KeyBackground);
		}
		else
		{
			style = detail;
		}
		GUI.Label(key, command.key ?? "—", style == detail ? mutedKey : keyStyle);
		GUI.Label(new Rect(x + size + 8, y, width - size - 8, Row), command.label, style);
	}

	private float KeyWidth(string key) => key == null ? 36 : Mathf.Max(36, Measure(key, keyStyle) + 12);

	private float Measure(string value, GUIStyle style)
	{
		content.text = value;
		return Mathf.Ceil(style.CalcSize(content).x);
	}

	private void HostStatus(PlayerControllerB player, string feedback)
	{
		Space(6);
		if (feedback != null)
		{
			Message(feedback);
		}
		if (player == null || player.isPlayerDead)
		{
			Message("Host dead");
		}
		else
		{
			var voice = StartOfRound.Instance.voiceChatModule;
			string mic = voice == null || !IngamePlayerSettings.Instance.settings.micEnabled
				? "Mic off" : voice.IsMuted ? "Mic muted" : "Mic open";
			string proximity = player.NearOtherPlayers(17f) ? "Crew nearby" : "Alone";
			string audio = $"{proximity}  ·  {mic}";
			float audioWidth = Measure(audio, status);
			float available = Width - 2 * Inset - audioWidth - 8;
			string listen = InputKeys.HOST_LISTEN_KEY.isPressed ? "Listening" : "Hold to listen";
			string key = InputKeys.HOST_LISTEN_KEY.displayName;
			bool fits = KeyWidth(key) + 8 + Measure(listen, detail) <= available;
			if (!fits)
			{
				Command((key, listen), detail);
			}
			Strip(Row, Band);
			if (fits)
			{
				Binding(left + Inset, available, (key, listen), detail);
			}
			GUI.Label(new Rect(left + Width - Inset - audioWidth, y, audioWidth, Row), audio, status);
			y += Row;
		}
		Footer();
	}

	private void Message(string message)
	{
		content.text = message;
		float height = note.CalcHeight(content, Width - 2 * Inset) + 10;
		Strip(height, Band);
		Fill(new Rect(left, y, 3, height), Accent);
		GUI.Label(new Rect(left + Inset, y, Width - 2 * Inset, height), message, note);
		y += height;
	}

	private void Footer()
	{
		Space(4);
		Pair(("Ctrl+Ins", "Settings"), (InputKeys.TOGGLE_UI_KEY.displayName, "Hide HUD"), detail);
		Space(6);
	}

	private void Divider()
	{
		Space(6);
		Strip(1, KeyBackground);
		y++;
		Space(6);
	}

	private void Strip(float height, Color color) => Fill(new Rect(left, y, Width, height), color);

	private void Space(float height)
	{
		Strip(height, Panel);
		y += height;
	}

	private static (string, string) CatalogToggle(bool extended) =>
		(InputKeys.EXTENDED_MODE_KEY.displayName, extended ? "Normal list" : "Extended list");

	private static string PageKeys() => $"{InputKeys.CYCLE_KEY_LEFT.displayName} / {InputKeys.CYCLE_KEY_RIGHT.displayName}";

	private static GUIStyle Label(int size, Color color, FontStyle weight = FontStyle.Normal, TextAnchor align = TextAnchor.MiddleLeft)
		=> new GUIStyle(GUI.skin.label)
		{
			fontSize = size,
			fontStyle = weight,
			alignment = align,
			clipping = TextClipping.Clip,
			padding = new RectOffset(),
			richText = false,
			wordWrap = false,
			normal = { textColor = color }
		};

	internal static void Fill(Rect rect, Color color)
	{
		Color previous = GUI.color;
		GUI.color = color;
		GUI.DrawTexture(rect, Texture2D.whiteTexture);
		GUI.color = previous;
	}
}
