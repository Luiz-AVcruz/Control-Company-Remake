using System;
using ControlCompanyRemake.Core.Input;
using UnityEngine;

namespace ControlCompanyRemake.Core;

internal class EnemyController : CustomPlayerController
{
	protected GameObject enemyGameObject;

	protected bool isAIControlled = false;

	protected bool controlEnemyRotation = true;

	protected bool controlEnemyMovement = true;

	protected bool lockEnemyRotationInput = false;

	public bool IsAIControlled => isAIControlled;

	public virtual void InitializeEnemyController(PlayerActions playerActions, GameObject enemyGameObject)
	{
	}

	public virtual bool CanControlEnemy()
	{
		return true;
	}

	private bool primaryHeld;
	private bool secondaryHeld;

	public void UpdateSkills(bool allowInput)
	{
		if (isAIControlled || !CanControlEnemy())
		{
			return;
		}
		lockEnemyRotationInput = allowInput && InputKeys.LOCK_ENEMY_ROTATION_KEY.isPressed;
		var primary = InputKeys.ENEMY_PRIMARY_SKILL_BUTTON;
		var secondary = InputKeys.ENEMY_SECONDARY_SKILL_BUTTON;
		if (allowInput && primary?.wasPressedThisFrame == true)
		{
			primaryHeld = true;
			UsePrimarySkillAction();
		}
		if (primaryHeld && (!allowInput || primary?.isPressed != true))
		{
			primaryHeld = false;
			ReleasePrimarySkillAction();
		}
		if (allowInput && secondary?.wasPressedThisFrame == true)
		{
			secondaryHeld = true;
			UseSecondarySkillAction();
		}
		if (secondaryHeld && (!allowInput || secondary?.isPressed != true))
		{
			secondaryHeld = false;
			ReleaseSecondarySkillAction();
		}
	}

	protected virtual void UsePrimarySkillAction() { }
	protected virtual void ReleasePrimarySkillAction() { }
	protected virtual void UseSecondarySkillAction() { }
	protected virtual void ReleaseSecondarySkillAction() { }

	protected virtual void EnableAIControl(bool enabled)
	{
		CheckInitialized();
		isAIControlled = enabled;
		ControlCompanyRemakePlugin.Instance.logger.LogMessage($"Enable AI control: {enabled}");
		if (IsAIControlled)
		{
			ToggleAIControlTrue();
		}
		else
		{
			ToggleAIControlFalse();
		}
	}

	protected virtual void ToggleAIControlTrue()
	{
	}

	protected virtual void ToggleAIControlFalse()
	{
	}

	public virtual void ToggleAIControl()
	{
		CheckInitialized();
		UpdateSkills(allowInput: false);
		EnableAIControl(!isAIControlled);
	}

	public virtual void DestroyAndCleanUp()
	{
		if (ShouldDestroyEnemyGameObjectOnCleanUp())
		{
			UnityEngine.Object.Destroy(enemyGameObject);
		}
		UnityEngine.Object.Destroy(base.gameObject);
	}

	protected virtual bool ShouldDestroyEnemyGameObjectOnCleanUp()
	{
		return true;
	}

	public virtual string GetPrimarySkillName()
	{
		return "";
	}

	public virtual string GetSecondarySkillName()
	{
		return "";
	}

	protected void CheckInitialized()
	{
		if (!isInitialized)
		{
			throw new Exception("Not initialized yet.");
		}
	}

	protected virtual void OnControllerColliderHit(ControllerColliderHit hit)
	{
		DoorLock component = hit.gameObject.GetComponent<DoorLock>();
		if (component != null)
		{
			doorOpener.OpenDoor(component);
		}
	}
}
