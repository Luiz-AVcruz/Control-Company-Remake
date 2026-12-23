using UnityEngine;

namespace ControlCompanyRemake.Core.Enemy;

internal class SandWormEnemyController : EnemyAIController
{
	private SandWormAI sandWormAI;

	private bool usedEmerge = false;

	public override void InitializeEnemyController(PlayerActions playerActions, GameObject enemyGameObject)
	{
		sandWormAI = (SandWormAI)GetEnemyAIFromEnemyGameObject(enemyGameObject);
		base.InitializeEnemyController(playerActions, enemyGameObject);
	}

	protected override void Move()
	{
		if (!IsEmerged() && !usedEmerge)
		{
			base.Move();
		}
	}

	protected override void LateUpdate()
	{
		bool surfaced = usedEmerge && !IsEmerged();
		usedEmerge = IsEmerged();
		if (surfaced)
		{
			// The attack ends at another spot, so follow the worm there.
			characterController.enabled = false;
			base.transform.position = enemyGameObject.transform.position;
			characterController.enabled = true;
		}
		controlEnemyMovement = !usedEmerge;
		controlEnemyRotation = !usedEmerge;
		base.LateUpdate();
	}

	protected override void UseSecondarySkillAction()
	{
		if (!IsEmerged() && !usedEmerge)
		{
			// The game cancels the attack when it finds no clear path over natural ground.
			sandWormAI.StartEmergeAnimation();
			usedEmerge = IsEmerged();
		}
	}

	public override string GetSecondarySkillName()
	{
		return usedEmerge ? "" : "Emerge";
	}

	private bool IsEmerged()
	{
		return sandWormAI.inEmergingState || sandWormAI.emerged;
	}
}
