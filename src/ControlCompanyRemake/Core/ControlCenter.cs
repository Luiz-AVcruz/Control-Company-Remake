using System;
using System.Collections.Generic;
using System.Linq;
using ControlCompanyRemake.Core.Config;
using ControlCompanyRemake.Core.Enemy;
using ControlCompanyRemake.Core.Enemy.NonStandardEnemy;
using ControlCompanyRemake.Core.Extentions;
using ControlCompanyRemake.Core.Input;
using ControlCompanyRemake.Core.UI;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.AI;

namespace ControlCompanyRemake.Core;

internal class ControlCenter : MonoBehaviour
{
	public enum Mode
	{
		HOST,
		GHOST,
		ENEMY
	}

	private enum EnemyCatalog { Auto, Interior, Exterior }

	public static ControlCenter Instance;
	public static bool LocalInputBlocked => Instance != null && (Instance.gameInputBlocked || Instance.settings.BlocksInput);

	private bool gameInputBlocked;
	private bool gameMenuOpen;

	private readonly SettingsMenu settings = new SettingsMenu();
	private EnemyCatalog enemyCatalog;
	private int spawnPageCount;
	private string feedback;
	private float feedbackUntil;
	private string Feedback => Time.unscaledTime < feedbackUntil ? feedback : null;
	private string controlledEnemyName;
	private bool crossAreaControl;
	private System.Random spawnPointRandom = new System.Random();

	private CustomPlayerController ghostController;

	private GameObject ghost;

	private EnemyController currentControlledEnemy;

	private PlayerControllerB currentTarget;

	private Mode currentMode = Mode.HOST;

	private bool? previousPushToTalk;

	private bool isExtendedModeEnabled = false;

	private bool scrapSpawnMode = false;

	private int currentSpawnScrapPage = 0;

	private const int scrapSpawnPageSize = 10;

	private int currentSpawnEnemiesPage = 0;

	private const int spawnEnemiesPageSize = 12;

	private List<ControllableEnemy> currentSpawnableEnemyList = new List<ControllableEnemy>();

	private bool loadedConfig = false;

	private bool showUI = true;

	private float gameStartedTime = 0f;

	private bool inRoundEndPhase = false;

	private bool isGhostIndoors = false;

	private List<ControllableEnemy> allIndoorEnemies = new List<ControllableEnemy>();

	private List<ControllableEnemy> allOutdoorEnemies = new List<ControllableEnemy>();

	private List<ControllableEnemy> indoorEnemiesOfLevel = new List<ControllableEnemy>();

	private List<ControllableEnemy> outdoorEnemiesOfLevel = new List<ControllableEnemy>();

	public Mode CurrentMode => currentMode;

	public Vector3? ViewPosition => currentMode == Mode.GHOST && ghost != null ? ghost.transform.position
		: currentMode == Mode.ENEMY && currentControlledEnemy != null ? currentControlledEnemy.transform.position : null;

	public bool IsCrossAreaControl => crossAreaControl;

	public EnemyController CurrentControlledEnemy => currentControlledEnemy;

	public bool IsGhostIndoors
	{
		get => isGhostIndoors;
		set
		{
			isGhostIndoors = value;
			RefreshEnemyPage(0);
		}
	}

	private void Awake()
	{
		Instance = this;
	}

	private void OnEnable()
	{
		if (!loadedConfig)
		{
			loadedConfig = true;
			ConfigManager.Instance.LoadPlayerConfig(reload: true);
		}
	}

	private void OnDisable()
	{
		settings.Reset();
		RestorePushToTalk();
	}

	private void Update()
	{
		bool activeRound = IsGameStarted();
		PlayerControllerB host = activeRound && IsHost() ? GameNetworkManager.Instance.localPlayerController : null;
		UpdateInputFocus(host);
		settings.Update(host, host != null && !inRoundEndPhase && !host.inTerminalMenu && !gameInputBlocked);
		if (host != null && currentMode != Mode.HOST)
		{
			host.isTypingChat = true;
		}
		if (host != null && currentMode == Mode.ENEMY && (currentControlledEnemy == null || EnemyWasRemoved()))
		{
			Vector3 position = currentControlledEnemy != null ? currentControlledEnemy.transform.position : ghost.transform.position;
			RemoveController();
			EnterGhost(position);
			ShowFeedback($"{controlledEnemyName} is no longer in the round.");
			return;
		}
		if (!activeRound || LocalInputBlocked)
		{
			if (host != null && currentControlledEnemy != null)
			{
				currentControlledEnemy.UpdateSkills(allowInput: false);
			}
			return;
		}
		if (InputKeys.TOGGLE_UI_KEY.wasPressedThisFrame)
		{
			showUI = !showUI;
		}
		gameStartedTime += Time.deltaTime;
		if (host == null || inRoundEndPhase)
		{
			return;
		}
		if (currentMode == Mode.HOST && !IsLiveTarget(currentTarget))
		{
			SetNextTargetPlayer(1);
		}
		if (ghost == null)
		{
			GameObject gameObject = new GameObject("ghost");
			ghostController = gameObject.AddComponent<CustomPlayerController>();
			ghostController.Initialize(GetHostPlayer().playerActions, CustomPlayerController.CameraMode.FIRST_PERSON);
			ghost = gameObject;
			ghost.SetActive(value: false);
			ControlCompanyRemakePlugin.Instance.logger.LogInfo("Creating ghost");
		}
		if (currentMode != Mode.HOST)
		{
			CustomPlayerController view = currentMode == Mode.GHOST ? ghostController : currentControlledEnemy;
			UseCamera(view);
			AudioListener remote = view.AudioListener;
			bool listenHere = InputKeys.HOST_LISTEN_KEY.isPressed && !host.isPlayerDead;
			remote.enabled = !listenHere;
			host.activeAudioListener.enabled = listenHere;
			ChangeAudioListener(listenHere ? host.activeAudioListener : remote);
		}
		InputUpdate();
	}

	private void UpdateInputFocus(PlayerControllerB host)
	{
		bool menuOpen = host != null && (host.inSpecialMenu || (host.quickMenuManager != null && host.quickMenuManager.isMenuOpen)
			|| (host.inTerminalMenu && ConfigManager.Instance.DisableWhileUsingTerminal) || IsChatOpen(host));
		// The key that dismissed a game menu still belongs to that menu.
		gameInputBlocked = menuOpen || gameMenuOpen || Keyboard.current == null;
		gameMenuOpen = menuOpen;
	}

	private bool IsChatOpen(PlayerControllerB host)
	{
		// Ghost and Monster use isTypingChat to suppress the player's movement.
		if (currentMode == Mode.HOST)
		{
			return host.isTypingChat;
		}
		var hud = HUDManager.Instance;
		return hud != null && hud.typingIndicator != null && hud.typingIndicator.enabled;
	}

	private void InputUpdate()
	{
		if (InputKeys.EXTENDED_MODE_KEY.wasPressedThisFrame)
		{
			isExtendedModeEnabled = !isExtendedModeEnabled;
			RefreshEnemyPage(0);
		}
		switch (currentMode)
		{
		case Mode.ENEMY:
			currentControlledEnemy.UpdateSkills(allowInput: true);
			if (InputKeys.EXIT_KEY.wasPressedThisFrame)
			{
				ExitEnemyMode(leaveEnemyWithAI: InputKeys.CanUseShiftWithExit && Keyboard.current.shiftKey.isPressed);
			}
			else if (!crossAreaControl && InputKeys.ENEMY_TOGGLE_AI_KEY.wasPressedThisFrame && currentControlledEnemy.CanControlEnemy())
			{
				currentControlledEnemy.ToggleAIControl();
				feedback = null;
			}
			else if (InputKeys.ENEMY_TOGGLE_LIGHT_KEY.wasPressedThisFrame)
			{
				currentControlledEnemy.ToggleLight();
			}
			break;
		case Mode.HOST:
			if (InputKeys.HOST_GHOST_MODE_KEY.wasPressedThisFrame && IsLiveTarget(currentTarget))
			{
				isGhostIndoors = currentTarget.isInsideFactory;
				EnterGhost(currentTarget.transform.position);
				EnableHostPlayer(enable: false);
			}
			else if (InputKeys.CYCLE_KEY_LEFT.wasPressedThisFrame)
			{
				SetNextTargetPlayer(-1);
			}
			else if (InputKeys.CYCLE_KEY_RIGHT.wasPressedThisFrame)
			{
				SetNextTargetPlayer(1);
			}
			if (!isExtendedModeEnabled || currentMode != Mode.HOST || GetHostPlayer().isPlayerDead)
			{
				break;
			}
			if (InputKeys.HOST_TELEPORT_TO_ENTRANCE_KEY.wasPressedThisFrame)
			{
				EntranceTeleport mainEntrance = GetMainEntrance(getMainEntranceThatIsOutside: true);
				if (mainEntrance != null)
				{
					mainEntrance.TeleportPlayer();
				}
			}
			else if (InputKeys.HOST_TELEPORT_TO_SHIP_KEY.wasPressedThisFrame)
			{
				TeleportToShip(GetHostPlayer());
			}
			break;
		case Mode.GHOST:
			if (InputKeys.EXIT_KEY.wasPressedThisFrame)
			{
				ghost.SetActive(false);
				currentMode = Mode.HOST;
				EnableHostPlayer(enable: true);
				break;
			}
			if (InputKeys.CATALOG_KEY.wasPressedThisFrame)
			{
				enemyCatalog = (EnemyCatalog)(((int)enemyCatalog + 1) % 3);
				RefreshEnemyPage(0);
				break;
			}
			if (InputKeys.CYCLE_KEY_LEFT.wasPressedThisFrame || InputKeys.CYCLE_KEY_RIGHT.wasPressedThisFrame)
			{
				RefreshEnemyPage(currentSpawnEnemiesPage + (InputKeys.CYCLE_KEY_LEFT.wasPressedThisFrame ? -1 : 1));
				break;
			}
			if (!scrapSpawnMode)
			{
				for (int i = 0; i < currentSpawnableEnemyList.Count && i < InputKeys.GHOST_SPAWN_ENEMY_KEYS.Count; i++)
				{
					if (InputKeys.GHOST_SPAWN_ENEMY_KEYS[i].wasPressedThisFrame)
					{
						TrySpawnSelectedEnemy(currentSpawnableEnemyList[i]);
						break;
					}
				}
			}
			else
			{
				List<Item> list = GetSpawnableScraps().Chunk(10).ToList()[currentSpawnScrapPage].ToList();
				for (int j = 0; j < InputKeys.GHOST_SPAWN_ENEMY_KEYS.Count && j < list.Count; j++)
				{
					if (InputKeys.GHOST_SPAWN_ENEMY_KEYS[j].wasPressedThisFrame)
					{
						SpawnScrap(list[j], ghost.transform.position);
						break;
					}
				}
			}
			if (scrapSpawnMode && Keyboard.current.downArrowKey.wasPressedThisFrame)
			{
				int num = Mathf.CeilToInt((float)GetSpawnableScraps().Count / 10f);
				ControlCompanyRemakePlugin.Instance.logger.LogMessage($"Total scraps: {GetSpawnableScraps().Count()}, final page of scrap: {num}");
				currentSpawnScrapPage++;
				if (currentSpawnScrapPage >= num)
				{
					currentSpawnScrapPage = 0;
				}
			}
			break;
		}
	}

	private void ExitEnemyMode(bool leaveEnemyWithAI)
	{
		EnemyController enemyController = currentControlledEnemy;
		if (leaveEnemyWithAI && (crossAreaControl || enemyController is not EnemyAIController { CanLeaveWithAI: true }))
		{
			ShowFeedback(!crossAreaControl && enemyController is EnemyAIController { SupportsAIHandoff: true }
				? $"Press {InputKeys.ENEMY_TOGGLE_AI_KEY.displayName} to give control to AI first."
				: $"Cannot leave this monster with AI. Press {InputKeys.EXIT_KEY.displayName} to exit.");
			return;
		}

		EnterGhost(enemyController.transform.position);
		RemoveController(leaveEnemyWithAI);
		if (leaveEnemyWithAI)
		{
			ShowFeedback($"{controlledEnemyName} is now under AI control.");
		}
	}

	private bool EnemyWasRemoved() => currentControlledEnemy is EnemyAIController controller && controller.EnemyAI == null;

	private void RemoveController(bool leaveEnemyWithAI = false)
	{
		if (currentControlledEnemy != null)
		{
			currentControlledEnemy.AudioListener.enabled = false;
			if (leaveEnemyWithAI || EnemyWasRemoved())
			{
				// Only discard the local controller. Cleanup would touch the network enemy.
				currentControlledEnemy.gameObject.SetActive(false);
				UnityEngine.Object.Destroy(currentControlledEnemy.gameObject);
			}
			else
			{
				currentControlledEnemy.DestroyAndCleanUp();
			}
		}
		currentControlledEnemy = null;
		crossAreaControl = false;
	}

	private void ChangeAudioListener(AudioListener audioListener)
	{
		StartOfRound.Instance.audioListener = audioListener;
	}

	private static void TeleportToShip(PlayerControllerB host)
	{
		StartOfRound round = StartOfRound.Instance;
		int id = (int)host.playerClientId;
		if (round.playerSpawnPositions == null || id < 0 || id >= round.playerSpawnPositions.Length || round.playerSpawnPositions[id] == null)
		{
			HUDManager.Instance.DisplayTip("Teleport to ship", "Ship spawn point unavailable.");
			return;
		}

		Vector3 position = (Vector3)(round.Call("GetPlayerSpawnPosition", id, false) ?? round.playerSpawnPositions[id].position);
		host.isInElevator = true;
		host.isInHangarShipRoom = true;
		host.isInsideFactory = false;
		host.velocityLastFrame = Vector3.zero;
		host.TeleportPlayer(position);
		round.SwitchIsInsideFactoryRpc(id, false);
		foreach (var item in host.ItemSlots)
		{
			if (item != null)
			{
				item.isInFactory = false;
			}
		}
		if (host.ItemOnlySlot != null)
		{
			host.ItemOnlySlot.isInFactory = false;
		}
		TimeOfDay.Instance.SetInsideLightingDimness(false, true);
		var presets = UnityEngine.Object.FindObjectOfType<AudioReverbPresets>();
		if (presets != null && presets.audioPresets.Length > 3)
		{
			presets.audioPresets[3].ChangeAudioReverbForPlayer(host);
		}
	}

	private EntranceTeleport GetMainEntrance(bool getMainEntranceThatIsOutside)
	{
		EntranceTeleport[] array = UnityEngine.Object.FindObjectsOfType<EntranceTeleport>(includeInactive: false);
		foreach (EntranceTeleport entranceTeleport in array)
		{
			if (entranceTeleport.entranceId != 0)
			{
				continue;
			}
			if (getMainEntranceThatIsOutside)
			{
				if (entranceTeleport.isEntranceToBuilding)
				{
					return entranceTeleport;
				}
			}
			else if (!entranceTeleport.isEntranceToBuilding)
			{
				return entranceTeleport;
			}
		}
		return null;
	}

	private void ShowFeedback(string message)
	{
		feedback = message;
		feedbackUntil = Time.unscaledTime + 4f;
	}

	private void OnGUI()
	{
		if (!settings.IsOpen && Event.current.type != EventType.Repaint)
		{
			return;
		}
		if (UIManager.Instance == null || Keyboard.current == null || !IsGameStarted() || (!showUI && !settings.IsOpen))
		{
			return;
		}
		UIManager.Instance.Render(settings, RenderHud);
	}

	private void RenderHud()
	{
		UIManager ui = UIManager.Instance;
		if (!IsHost())
		{
			if (gameStartedTime < 30f)
			{
				ui.RenderNotHostLabel();
			}
			return;
		}
		PlayerControllerB host = GameNetworkManager.Instance.localPlayerController;
		if (host == null || inRoundEndPhase || gameInputBlocked)
		{
			return;
		}
		switch (currentMode)
		{
			case Mode.ENEMY:
				if (currentControlledEnemy != null && !EnemyWasRemoved())
				{
					ui.RenderMonster(currentControlledEnemy, controlledEnemyName, crossAreaControl, host, Feedback);
				}
				break;
			case Mode.HOST:
				ui.RenderHost(currentTarget, isExtendedModeEnabled, !host.isPlayerDead);
				break;
			case Mode.GHOST:
				if (scrapSpawnMode)
				{
					ui.RenderScrap(GetSpawnableScraps().Skip(currentSpawnScrapPage * scrapSpawnPageSize).Take(scrapSpawnPageSize).ToList(), host);
					break;
				}
				ui.RenderGhost(enemyCatalog.ToString(), isGhostIndoors, currentSpawnEnemiesPage + 1, spawnPageCount,
					currentSpawnableEnemyList, Feedback, host, isExtendedModeEnabled);
				break;
		}
	}

	private void EnterGhost(Vector3 position)
	{
		ghost.transform.SetPositionAndRotation(position + Vector3.up * 0.5f, Quaternion.identity);
		ghost.SetActive(true);
		ghostController.AudioListener.enabled = true;
		ghostController.EnableLight(isGhostIndoors);
		UseCamera(ghostController);
		ChangeAudioListener(ghostController.AudioListener);
		RefreshEnemyPage(currentMode == Mode.ENEMY ? currentSpawnEnemiesPage : 0);
		currentMode = Mode.GHOST;
	}

	private static void UseCamera(CustomPlayerController view)
	{
		// Enemy animators, foliage and weather effects follow the game's active camera.
		StartOfRound round = StartOfRound.Instance;
		if (round.activeCamera != view.Camera)
		{
			round.activeCamera.enabled = false;
			round.SwitchCamera(view.Camera);
		}
	}

	private void EnableHostPlayer(bool enable)
	{
		PlayerControllerB hostPlayer = GetHostPlayer();
		hostPlayer.isTypingChat = !enable;
		if (enable)
		{
			RestorePushToTalk();
			hostPlayer.activeAudioListener.enabled = true;
			hostPlayer.playerActions.Movement.PingScan.Enable();
			ChangeAudioListener(hostPlayer.activeAudioListener);
			StartOfRound round = StartOfRound.Instance;
			round.SwitchCamera(hostPlayer.isPlayerDead ? round.spectateCamera : hostPlayer.gameplayCamera);
			if (!hostPlayer.isPlayerDead)
			{
				// Damage taken in Ghost or Monster mode was kept off the HUD.
				HUDManager.Instance.UpdateHealthUI(hostPlayer.health, hurtPlayer: false);
			}
		}
		else
		{
			if (ConfigManager.Instance.ForcePushToTalkWhileInMonsterMode)
			{
				previousPushToTalk = IngamePlayerSettings.Instance.settings.pushToTalk;
				IngamePlayerSettings.Instance.settings.pushToTalk = true;
			}
			hostPlayer.activeAudioListener.enabled = false;
			hostPlayer.playerActions.Movement.PingScan.Disable();
		}
	}

	private void RestorePushToTalk()
	{
		if (previousPushToTalk.HasValue && IngamePlayerSettings.Instance != null)
		{
			IngamePlayerSettings.Instance.settings.pushToTalk = previousPushToTalk.Value;
		}
		previousPushToTalk = null;
	}

	private static bool IsLiveTarget(PlayerControllerB player) =>
		player != null && player.isPlayerControlled && !player.isPlayerDead;

	private void SetNextTargetPlayer(int direction)
	{
		var players = StartOfRound.Instance.allPlayerScripts;
		int index = currentTarget == null ? -1 : Array.IndexOf(players, currentTarget);
		if (index < 0 && direction < 0)
		{
			index = 0;
		}
		for (int i = 0; i < players.Length; i++)
		{
			index = (index + direction + players.Length) % players.Length;
			if (IsLiveTarget(players[index]))
			{
				currentTarget = players[index];
				return;
			}
		}
		currentTarget = null;
	}

	private bool SelectedCatalogIsIndoors => enemyCatalog == EnemyCatalog.Auto ? isGhostIndoors : enemyCatalog == EnemyCatalog.Interior;

	private bool IsCrossAreaCatalog => SelectedCatalogIsIndoors != isGhostIndoors;

	private void RefreshEnemyPage(int page)
	{
		List<ControllableEnemy> enemies = GetSpawnableEnemies(SelectedCatalogIsIndoors);
		spawnPageCount = (enemies.Count + spawnEnemiesPageSize - 1) / spawnEnemiesPageSize;
		currentSpawnEnemiesPage = spawnPageCount == 0 ? 0 : (page % spawnPageCount + spawnPageCount) % spawnPageCount;
		currentSpawnableEnemyList = enemies.Skip(currentSpawnEnemiesPage * spawnEnemiesPageSize).Take(spawnEnemiesPageSize).ToList();
		feedback = null;
	}

	public List<SpawnableEnemyWithRarity> GetDaytimeEnemies()
	{
		return new List<SpawnableEnemyWithRarity>(GetCurrentLevel().DaytimeEnemies);
	}

	public void StartOfRoundInitialization()
	{
		allIndoorEnemies = GetAllIndoorEnemiesAcrossAllMapsList();
		allOutdoorEnemies = GetAllOutdoorEnemiesAcrossAllMapsList();
		indoorEnemiesOfLevel = new List<ControllableEnemy>(from enemy in GetCurrentLevel().Enemies
			select ControllableEnemy.FromSpawnableEnemy(enemy) into x
			where x != null
			select x);
		outdoorEnemiesOfLevel = new List<ControllableEnemy>(from enemy in GetCurrentLevel().OutsideEnemies.Concat(GetCurrentLevel().DaytimeEnemies)
			select ControllableEnemy.FromSpawnableEnemy(enemy) into x
			where x != null
			select x);
		ControllableEnemy maskedEnemy = GetMaskedEnemy();
		if (maskedEnemy != null)
		{
			indoorEnemiesOfLevel.Add(maskedEnemy);
			outdoorEnemiesOfLevel.Add(maskedEnemy);
			allIndoorEnemies.Add(maskedEnemy);
			allOutdoorEnemies.Add(maskedEnemy);
		}
		ControllableEnemy companyMonsterEnemy = GetCompanyMonsterEnemy();
		if (companyMonsterEnemy != null)
		{
			indoorEnemiesOfLevel.Add(companyMonsterEnemy);
			outdoorEnemiesOfLevel.Add(companyMonsterEnemy);
			allIndoorEnemies.Add(companyMonsterEnemy);
			allOutdoorEnemies.Add(companyMonsterEnemy);
		}
		ControllableEnemy secretEnemy = GetSecretEnemy();
		if (secretEnemy != null)
		{
			indoorEnemiesOfLevel.Insert(0, secretEnemy);
			allIndoorEnemies.Insert(0, secretEnemy);
		}
		indoorEnemiesOfLevel = indoorEnemiesOfLevel.DedupeBy((ControllableEnemy enemy) => enemy.EnemyName).ToList();
		outdoorEnemiesOfLevel = outdoorEnemiesOfLevel.DedupeBy((ControllableEnemy enemy) => enemy.EnemyName).ToList();
		allIndoorEnemies = allIndoorEnemies.DedupeBy((ControllableEnemy enemy) => enemy.EnemyName).ToList();
		allOutdoorEnemies = allOutdoorEnemies.DedupeBy((ControllableEnemy enemy) => enemy.EnemyName).ToList();
		gameStartedTime = 0f;
		spawnPointRandom = new System.Random(StartOfRound.Instance.randomMapSeed + 888);
		currentTarget = GetHostPlayer();
		ResetToDefault();
		inRoundEndPhase = false;
		ControlCompanyRemakePlugin.Instance.logger.LogMessage("Start of round initialization completed.");
	}

	public void EndOfRoundCleanUp()
	{
		ResetToDefault();
		inRoundEndPhase = true;
		ControlCompanyRemakePlugin.Instance.logger.LogMessage("End of round clean up completed.");
	}

	private void ResetToDefault()
	{
		settings.Reset();
		if (currentMode != Mode.HOST)
		{
			currentMode = Mode.HOST;
			EnableHostPlayer(enable: true);
		}
		if (ghost != null)
		{
			ghost.SetActive(false);
			UnityEngine.Object.Destroy(ghost);
			ghost = null;
		}
		RemoveController();
		enemyCatalog = EnemyCatalog.Auto;
		RefreshEnemyPage(0);
		ControlCompanyRemakePlugin.Instance.logger.LogMessage("Reset to default.");
	}

	public PlayerControllerB GetHostPlayer()
	{
		return RoundManager.Instance.playersManager.allPlayerObjects[0].GetComponentInChildren<PlayerControllerB>();
	}

	public List<PlayerControllerB> GetDeadPlayers()
	{
		return (from player in GetAllPlayers()
			where player.isPlayerDead
			select player).ToList();
	}

	public List<PlayerControllerB> GetAllPlayers()
	{
		List<PlayerControllerB> list = new List<PlayerControllerB>();
		GameObject[] allPlayerObjects = RoundManager.Instance.playersManager.allPlayerObjects;
		for (int i = 0; i < allPlayerObjects.Length; i++)
		{
			PlayerControllerB componentInChildren = allPlayerObjects[i].GetComponentInChildren<PlayerControllerB>();
			if (componentInChildren != null && componentInChildren.isPlayerControlled)
			{
				list.Add(componentInChildren);
			}
		}
		return list;
	}

	public bool DoesCurrentLevelExist()
	{
		return GetCurrentLevel() != null;
	}

	public bool IsGameStarted()
	{
		return RoundManager.Instance != null && RoundManager.Instance.currentLevel != null && GameNetworkManager.Instance != null && GameNetworkManager.Instance.gameHasStarted && StartOfRound.Instance != null && !StartOfRound.Instance.inShipPhase;
	}

	public SelectableLevel GetCurrentLevel()
	{
		return RoundManager.Instance.currentLevel;
	}

	public StartOfRound GetPlayersManager()
	{
		return RoundManager.Instance.playersManager;
	}

	private bool IsHost()
	{
		return RoundManager.Instance.IsHost;
	}

	public List<Item> GetSpawnableScraps()
	{
		return StartOfRound.Instance.allItemsList.itemsList;
	}

	public List<ControllableEnemy> GetPagedSpawnableEnemies()
	{
		return currentSpawnableEnemyList;
	}

	private List<ControllableEnemy> GetSpawnableEnemies(bool indoors)
	{
		if (isExtendedModeEnabled)
		{
			return indoors ? allIndoorEnemies : allOutdoorEnemies;
		}
		return indoors ? indoorEnemiesOfLevel : outdoorEnemiesOfLevel;
	}

	public List<ControllableEnemy> GetAllIndoorEnemiesAcrossAllMapsList()
	{
		HashSet<string> hashSet = new HashSet<string>();
		List<ControllableEnemy> list = new List<ControllableEnemy>();
		SelectableLevel[] levels = StartOfRound.Instance.levels;
		foreach (SelectableLevel selectableLevel in levels)
		{
			if (!(selectableLevel != null))
			{
				continue;
			}
			foreach (SpawnableEnemyWithRarity enemy in selectableLevel.Enemies)
			{
				if (enemy.enemyType != null && !hashSet.Contains(enemy.enemyType.enemyName))
				{
					hashSet.Add(enemy.enemyType.enemyName);
					ControllableEnemy controllableEnemy = ControllableEnemy.FromSpawnableEnemy(enemy);
					if (controllableEnemy != null)
					{
						list.Add(controllableEnemy);
					}
				}
			}
		}
		return list;
	}

	public List<ControllableEnemy> GetAllOutdoorEnemiesAcrossAllMapsList()
	{
		HashSet<string> hashSet = new HashSet<string>();
		List<ControllableEnemy> list = new List<ControllableEnemy>();
		SelectableLevel[] levels = StartOfRound.Instance.levels;
		foreach (SelectableLevel selectableLevel in levels)
		{
			if (!(selectableLevel != null))
			{
				continue;
			}
			IEnumerable<SpawnableEnemyWithRarity> enumerable = selectableLevel.OutsideEnemies.Concat(selectableLevel.DaytimeEnemies);
			foreach (SpawnableEnemyWithRarity item in enumerable)
			{
				if (item.enemyType != null && !hashSet.Contains(item.enemyType.enemyName))
				{
					hashSet.Add(item.enemyType.enemyName);
					ControllableEnemy controllableEnemy = ControllableEnemy.FromSpawnableEnemy(item);
					if (controllableEnemy != null)
					{
						list.Add(controllableEnemy);
					}
				}
			}
		}
		return list;
	}

	public ControllableEnemy GetMaskedEnemy()
	{
		SelectableLevel[] levels = StartOfRound.Instance.levels;
		foreach (SelectableLevel selectableLevel in levels)
		{
			foreach (SpawnableEnemyWithRarity enemy in selectableLevel.Enemies)
			{
				EnemyAI enemyAI = enemy.enemyType?.enemyPrefab?.GetComponent<EnemyAI>();
				if (enemyAI != null && enemyAI.GetType() == typeof(MaskedPlayerEnemy))
				{
					return ControllableEnemy.FromSpawnableEnemy(enemy);
				}
			}
		}
		return null;
	}

	private ControllableEnemy GetSecretEnemy()
	{
		UnityEngine.Object[] array = Resources.FindObjectsOfTypeAll(typeof(EnemyAI));
		UnityEngine.Object[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			EnemyAI enemyAI = (EnemyAI)array2[i];
			if (enemyAI.GetType() == typeof(TestEnemy))
			{
				return ControllableEnemy.FromEnemyAI(enemyAI);
			}
		}
		return null;
	}

	private GameObject SpawnScrap(Item scrap, Vector3 position)
	{
		GameObject gameObject = UnityEngine.Object.Instantiate(scrap.spawnPrefab, position, Quaternion.identity);
		GrabbableObject componentInChildren = gameObject.GetComponentInChildren<GrabbableObject>();
		componentInChildren.transform.rotation = Quaternion.Euler(componentInChildren.itemProperties.restingRotation);
		gameObject.GetComponentInChildren<NetworkObject>().Spawn(destroyWithScene: true);
		return gameObject;
	}

	private void TrySpawnSelectedEnemy(ControllableEnemy enemy)
	{
		bool crossArea = IsCrossAreaCatalog && !enemy.OverrideEnemyPrefab;
		Vector3 position = ghost.transform.position;
		Quaternion rotation = ghost.transform.rotation;
		if (crossArea)
		{
			NavMeshAgent agent = enemy.EnemyPrefab.GetComponentInChildren<NavMeshAgent>();
			if (agent == null || !NavMesh.SamplePosition(position, out NavMeshHit hit, 1.5f,
				new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask }))
			{
				ShowFeedback($"{enemy.EnemyName}: no navigable ground nearby.");
				return;
			}
			position = hit.position;
		}
		else if (!enemy.OverrideEnemySpawnLocation && ConfigManager.Instance.UseEnemySpawningBehaviour)
		{
			System.Random random = spawnPointRandom;
			if (isGhostIndoors)
			{
				RoundManager.Instance.RefreshEnemyVents();
				Transform[] points = (RoundManager.Instance.allEnemyVents ?? Array.Empty<EnemyVent>())
					.Where(vent => vent != null && vent.floorNode != null).Select(vent => vent.floorNode).ToArray();
				if (points.Length > 0)
				{
					Transform point = points[random.Next(points.Length)];
					position = point.position;
					rotation = point.rotation;
				}
			}
			else
			{
				GameObject[] points = GameObject.FindGameObjectsWithTag("OutsideAINode");
				if (points.Length > 0)
				{
					position = points[random.Next(points.Length)].transform.position;
				}
			}
		}

		EnemyController controller = SpawnControllableEnemy(enemy, position, rotation, crossArea);
		if (controller == null)
		{
			ShowFeedback($"{enemy.EnemyName}: spawn failed. See BepInEx log.");
			return;
		}
		currentControlledEnemy = controller;
		controlledEnemyName = enemy.EnemyName;
		crossAreaControl = crossArea;
		feedback = null;
		UseCamera(controller);
		ghost.SetActive(false);
		currentMode = Mode.ENEMY;
	}

	internal void ApplyCrossAreaAfterEnemyStart(EnemyAI enemy)
	{
		// EnemyAI.Start resets isOutside to the prefab's native value.
		if (crossAreaControl && currentControlledEnemy is EnemyAIController controller && controller.EnemyAI == enemy)
		{
			enemy.SetEnemyOutside(!isGhostIndoors);
		}
	}

	private EnemyController SpawnControllableEnemy(ControllableEnemy enemy, Vector3 position, Quaternion rotation, bool crossArea)
	{
		Vector3 spawnPosition = enemy.OverrideEnemySpawnLocation ? enemy.EnemySpawnLocationOverride
			: crossArea ? position : position + new Vector3(0f, 0.5f, 0f);
		GameObject enemyObject = null;
		GameObject controllerObject = null;
		NetworkObject networkObject = null;
		try
		{
			enemyObject = enemy.OverrideEnemyPrefab ? enemy.EnemyGameObject
				: UnityEngine.Object.Instantiate(enemy.EnemyPrefab, spawnPosition, Quaternion.identity);
			if (!enemy.OverrideEnemyPrefab)
			{
				networkObject = enemyObject.GetComponentInChildren<NetworkObject>();
				if (networkObject == null)
				{
					throw new InvalidOperationException("Missing enemy NetworkObject.");
				}
				EnemyAI ai = enemyObject.GetComponentInChildren<EnemyAI>();
				// The game refunds this enemy's power when it dies or despawns, but this spawn never charged it.
				ai.removedPowerLevel = true;
				if (crossArea)
				{
					// EnemyAI.Start has not populated its agent reference yet.
					ai.isOutside = !isGhostIndoors;
					if (!enemyObject.GetComponentInChildren<NavMeshAgent>().isOnNavMesh)
					{
						throw new InvalidOperationException("Enemy does not have navigable ground at the spawn point.");
					}
				}
				networkObject.Spawn(destroyWithScene: true);
			}
			controllerObject = new GameObject("enemy_controller");
			controllerObject.transform.SetPositionAndRotation(spawnPosition, rotation);
			EnemyController controller = enemy.CreateAndAttachEnemyControllerFunc(enemyObject, controllerObject);
			controller.InitializeEnemyController(GetHostPlayer().playerActions, enemyObject);
			controller.EnableLight(isGhostIndoors);
			RegisterSpawnedEnemy(controller);
			ChangeAudioListener(controller.AudioListener);
			return controller;
		}
		catch (Exception ex)
		{
			ControlCompanyRemakePlugin.Instance.logger.LogError($"Could not spawn {enemy.EnemyName}: {ex}");
			UnityEngine.Object.Destroy(controllerObject);
			if (!enemy.OverrideEnemyPrefab)
			{
				if (networkObject != null && networkObject.IsSpawned)
				{
					networkObject.Despawn();
				}
				else
				{
					UnityEngine.Object.Destroy(enemyObject);
				}
			}
			return null;
		}
	}

	private static void RegisterSpawnedEnemy(EnemyController enemyController)
	{
		EnemyAI enemyAI = (enemyController as EnemyAIController)?.EnemyAI;
		if (enemyAI == null)
		{
			return;
		}

		RoundManager roundManager = RoundManager.Instance;
		if (roundManager == null)
		{
			return;
		}

		List<EnemyAI> spawnedEnemies = roundManager.SpawnedEnemies;
		if (spawnedEnemies != null && !spawnedEnemies.Contains(enemyAI))
		{
			spawnedEnemies.Add(enemyAI);
		}
	}

	private GameObject GetTurretPrefab()
	{
		SelectableLevel[] levels = StartOfRound.Instance.levels;
		foreach (SelectableLevel selectableLevel in levels)
		{
			SpawnableMapObject[] spawnableMapObjects = selectableLevel.spawnableMapObjects;
			foreach (SpawnableMapObject spawnableMapObject in spawnableMapObjects)
			{
				if (spawnableMapObject?.prefabToSpawn?.GetComponentInChildren<Turret>() != null)
				{
					return spawnableMapObject.prefabToSpawn;
				}
			}
		}
		return null;
	}

	private EnemyController SpawnControllableTurret(Vector3 position, Quaternion rotation)
	{
		GameObject turretPrefab = GetTurretPrefab();
		if (turretPrefab == null)
		{
			ControlCompanyRemakePlugin.Instance.logger.LogDebug("Cannot find turret prefab in current level");
			return null;
		}
		GameObject gameObject = UnityEngine.Object.Instantiate(turretPrefab, position, rotation);
		gameObject.GetComponentInChildren<NetworkObject>().Spawn(destroyWithScene: true);
		GameObject gameObject2 = new GameObject("enemy_controller");
		gameObject2.transform.position = position + new Vector3(0f, 0.5f, 0f);
		gameObject2.transform.rotation = rotation;
		TurretEnemyController turretEnemyController = gameObject2.AddComponent<TurretEnemyController>();
		turretEnemyController.InitializeEnemyController(GetHostPlayer().playerActions, gameObject);
		turretEnemyController.EnableLight(enable: true);
		return turretEnemyController;
	}

	private ControllableEnemy GetCompanyMonsterEnemy()
	{
		DepositItemsDesk depositItemsDesk = UnityEngine.Object.FindObjectOfType<DepositItemsDesk>();
		if (depositItemsDesk == null)
		{
			return null;
		}
		GameObject gameObject = GameObject.Find("BellDinger");
		return new ControllableEnemy
		{
			EnemyName = "Company Monster",
			OverrideEnemyPrefab = true,
			EnemyGameObject = depositItemsDesk.gameObject,
			OverrideEnemySpawnLocation = true,
			EnemySpawnLocationOverride = ((gameObject != null) ? gameObject.transform.position : depositItemsDesk.transform.position),
			CreateAndAttachEnemyControllerFunc = (GameObject enemyGameObject, GameObject enemyController) => enemyController.AddComponent<CompanyMonsterController>()
		};
	}
}
