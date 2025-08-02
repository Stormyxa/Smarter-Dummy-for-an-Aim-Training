using Exiled.API.Features;
using MEC;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using InventorySystem.Items.Firearms.Modules;
using Interactables.Interobjects.DoorUtils;
using Firearm = Exiled.API.Features.Items.Firearm;
using Random = UnityEngine.Random;
using Exiled.API.Enums;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using InventorySystem.Items.Usables;

namespace Dboy
{
    public static class DummyAI
    {
        private enum DuelState { Engaging, Searching, Pushing, JukeReloading, TakingCover }
        private static bool IsDummyValid(Player dummy) => dummy != null && dummy.IsConnected && dummy.IsNPC && DboyPlugin.ControlledDummies.ContainsKey(dummy.Id);
        private const float DummyCenterOffset = 1.0f;
        private static readonly int PlayerShootableMask = LayerMask.GetMask("Default", "Player", "Hitbox", "Glass", "CCTV");
        private static readonly int EnvironmentMask = LayerMask.GetMask("Default", "Glass", "Interactable");
        
        public static IEnumerator<float> DuelCoroutine(DummyState state)
        {
            Player dummy = state.DummyPlayer;
            Player target = null;
            
            Firearm firearm = null;
            AutomaticActionModule automaticModule = null;
            AnimatorReloaderModuleBase reloaderModule = null;
            
            DuelState duelState = DuelState.Searching;
            Vector3 lastKnownPosition = Vector3.zero;
            float timeSinceLastSeen = 0f;
            Vector3 moveTarget = dummy.Position;
            
            float timeUntilNextShot = 0f;
            float timeUntilMoveDecision = 0f;
            
            float stuckTimer = 0f;
            Vector3 lastPosition = dummy.Position;

            while (IsDummyValid(dummy) && state.IsDueling)
            {
                yield return Timing.WaitForOneFrame;

                firearm = dummy.CurrentItem as Firearm;
                if (firearm == null)
                {
                    var gun = dummy.Items.FirstOrDefault(i => i is Firearm);
                    if (gun != null) dummy.CurrentItem = gun;
                    continue;
                }
                
                automaticModule = firearm.Base.Modules.FirstOrDefault(m => m is AutomaticActionModule) as AutomaticActionModule;
                reloaderModule = firearm.Base.Modules.FirstOrDefault(m => m is AnimatorReloaderModuleBase) as AnimatorReloaderModuleBase;

                if (automaticModule == null || reloaderModule == null) continue;
                
                target = Player.List
                    .Where(p => !p.IsNPC && p.IsAlive && p.Id != dummy.Id && p.Role.Team != Team.SCPs)
                    .OrderBy(p => Vector3.Distance(p.Position, dummy.Position))
                    .FirstOrDefault();

                if (target == null) continue;
                
                bool hasLineOfSight = HasLineOfSight(dummy, target);

                if (hasLineOfSight)
                {
                    timeSinceLastSeen = 0;
                    lastKnownPosition = target.Position;
                    if(duelState != DuelState.JukeReloading) duelState = DuelState.Engaging;
                }
                else
                {
                    timeSinceLastSeen += Time.deltaTime;
                    if(duelState == DuelState.Engaging) duelState = DuelState.Searching;
                }
                
                bool isReloading = reloaderModule.IsReloading;

                if (firearm.MagazineAmmo == 0 && !isReloading)
                {
                    reloaderModule.ClientTryReload();
                    duelState = state.DuelDifficulty == 3 ? DuelState.JukeReloading : DuelState.TakingCover;
                }

                timeUntilMoveDecision -= Time.deltaTime;
                if(timeUntilMoveDecision <= 0)
                {
                    timeUntilMoveDecision = Random.Range(0.5f, 1.5f);
                    UpdateMoveTarget(state, target, duelState, lastKnownPosition, ref moveTarget);
                }
                
                AimAtTarget(state, target, hasLineOfSight, lastKnownPosition);
                MoveToTargetFrame(state, moveTarget);
                CheckForJumpableObstacles(state);

                if(isReloading)
                {
                    if(duelState == DuelState.JukeReloading) JukeReload(state, ref moveTarget);
                    continue;
                }
                
                if(duelState == DuelState.JukeReloading) duelState = DuelState.Engaging;

                if (hasLineOfSight)
                {
                    EngageTarget(state, target, automaticModule, ref timeUntilNextShot);
                }
                
                if (Vector3.Distance(dummy.Position, lastPosition) < 0.1f * Time.deltaTime)
                    stuckTimer += Time.deltaTime;
                else
                    stuckTimer = 0f;

                if (stuckTimer > 1.5f)
                {
                    Navigate(state, ref moveTarget, true); 
                    stuckTimer = 0f;
                }
                lastPosition = dummy.Position;
                
                switch (duelState)
                {
                    case DuelState.Searching:
                        if (state.DuelDifficulty == 3 && timeSinceLastSeen > 4f)
                            duelState = DuelState.Pushing;
                        break;
                    case DuelState.Pushing:
                        if (Vector3.Distance(dummy.Position, lastKnownPosition) < 2f)
                            duelState = DuelState.Searching;
                        break;
                    case DuelState.TakingCover:
                        if (Vector3.Distance(dummy.Position, moveTarget) < 1.5f)
                            duelState = DuelState.Searching;
                        break;
                }
            }
        }

        private static void UpdateMoveTarget(DummyState state, Player target, DuelState duelState, Vector3 lastKnownPosition, ref Vector3 moveTarget)
        {
            Player dummy = state.DummyPlayer;
            float distance = Vector3.Distance(dummy.Position, target.Position);

            switch(duelState)
            {
                case DuelState.Engaging:
                    state.CurrentSpeed = (distance < 8f) ? 3.9f : 5.35f;
                    Vector3 strafeDir = Random.value > 0.5f ? dummy.Transform.right : -dummy.Transform.right;
                    
                    if(distance > 15f) moveTarget = target.Position + (strafeDir * Random.Range(3f, 6f));
                    else if(distance < 8f) moveTarget = dummy.Position + (dummy.Position - target.Position).normalized * Random.Range(4f, 7f) + (strafeDir * Random.Range(3f, 6f));
                    else moveTarget = dummy.Position + strafeDir * Random.Range(5f, 8f);
                    break;
                case DuelState.Searching:
                case DuelState.Pushing:
                    state.CurrentSpeed = (duelState == DuelState.Pushing && Vector3.Distance(dummy.Position, lastKnownPosition) < 5f) ? 5.35f : 1.6f;
                    moveTarget = lastKnownPosition;
                    break;
                case DuelState.TakingCover:
                    state.CurrentSpeed = 5.35f;
                    moveTarget = FindCover(dummy, target.Position);
                    break;
            }
            Navigate(state, ref moveTarget);
        }

        private static void EngageTarget(DummyState state, Player target, AutomaticActionModule automaticModule, ref float timeUntilNextShot)
        {
            timeUntilNextShot -= Time.deltaTime;
            
            if (timeUntilNextShot <= 0)
            {
                automaticModule.ServerShoot(target.ReferenceHub);
                timeUntilNextShot = automaticModule.TimeBetweenShots;
                
                switch (state.DuelDifficulty)
                {
                    case 1: timeUntilNextShot *= 1.5f; break; // Slower fire rate on easy
                    case 2: timeUntilNextShot *= 1.2f; break; // Slightly slower on medium
                    case 3: break; // Max fire rate on hard
                }
            }
        }
        
        private static void JukeReload(DummyState state, ref Vector3 moveTarget)
        {
            Player dummy = state.DummyPlayer;
            state.IsLookingAtPlayer = false;

            if (Vector3.Distance(dummy.Position, moveTarget) < 2f)
            {
                dummy.Transform.Rotate(0, Random.Range(-120f, 120f), 0);
                MovementRoutines.JumpAnimation(dummy, state.IndividualConfig.JumpHeight, state.IndividualConfig.JumpDuration);
                Vector3 jukeDir = (Random.value > 0.5f ? dummy.Transform.right : -dummy.Transform.right);
                moveTarget = dummy.Position + jukeDir * Random.Range(4f, 6f);
            }
            state.IsLookingAtPlayer = true;
        }

        private static void Navigate(DummyState state, ref Vector3 targetPosition, bool forceNewPath = false)
        {
            Player dummy = state.DummyPlayer;
            Vector3 direction = (targetPosition - dummy.Position).normalized;
            
            if (forceNewPath || Physics.Raycast(dummy.Position + Vector3.up * 0.5f, direction, 2.5f, EnvironmentMask))
            {
                targetPosition = FindBestPath(dummy, targetPosition);
            }
            
            if (Physics.Raycast(dummy.CameraTransform.position, dummy.Transform.forward, out RaycastHit doorHit, 2.5f, LayerMask.GetMask("Interactable")))
            {
                DoorVariant door = doorHit.collider.GetComponentInParent<DoorVariant>();
                if (door != null && !door.IsConsideredOpen() && door.ActiveLocks == 0)
                {
                    door.ServerInteract(dummy.ReferenceHub, 0);
                }
            }
        }
        
        private static Vector3 FindBestPath(Player dummy, Vector3 targetPosition)
        {
            Vector3 toTargetDir = (targetPosition - dummy.Position).normalized;
            float bestScore = -1;
            Vector3 bestDirection = dummy.Transform.forward;
            
            for(int i=0; i < 8; i++)
            {
                Vector3 dir = Quaternion.Euler(0, i * 45, 0) * dummy.Transform.forward;
                float distance = Physics.Raycast(dummy.Position + Vector3.up * 0.5f, dir, out RaycastHit hit, 15f, EnvironmentMask) ? hit.distance : 15f;
                float dot = Vector3.Dot(dir, toTargetDir);

                float score = distance + (dot * 10f);
                if(score > bestScore)
                {
                    bestScore = score;
                    bestDirection = dir;
                }
            }
            return dummy.Position + bestDirection * 10f;
        }

        public static void MoveToTargetFrame(DummyState state, Vector3 target)
        {
            Vector3 currentPos = state.DummyPlayer.Position;
            Vector3 direction = (target - currentPos).normalized;
            direction.y = 0; 

            Vector3 nextPos = currentPos + direction * state.CurrentSpeed * Time.deltaTime;

            if (Physics.Raycast(new Vector3(nextPos.x, currentPos.y + DummyCenterOffset, nextPos.z), Vector3.down, out RaycastHit hit, 5.0f, (LayerMask)1))
            {
                state.DummyPlayer.Position = new Vector3(nextPos.x, hit.point.y + DummyCenterOffset, nextPos.z);
            }
            else
            {
                state.DummyPlayer.Position = nextPos;
            }
        }

        private static void AimAtTarget(DummyState state, Player target, bool hasLos, Vector3 lastKnownPos)
        {
            Player dummy = state.DummyPlayer;
            if (dummy.Role is not IFpcRole fpcRole) return;
            
            var mouseLook = fpcRole.FpcModule.MouseLook;
            Vector3 targetPos = hasLos ? target.Position : lastKnownPos;

            float error = 0f;
            if (hasLos)
            {
                switch (state.DuelDifficulty)
                {
                    case 1: error = 0.8f; break;
                    case 2: error = 0.4f; break;
                    case 3: error = Random.value < 0.1f ? 0.2f : 0f; break; // Hard has a 10% chance for a small miss
                }
            }
            
            targetPos += new Vector3(Random.Range(-error, error), Random.Range(-error, error), Random.Range(-error, error));
            
            Vector3 direction = targetPos - dummy.CameraTransform.position;
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            
            mouseLook.CurrentHorizontal = targetRotation.eulerAngles.y;
            mouseLook.CurrentVertical = targetRotation.eulerAngles.x;
        }

        private static void CheckForJumpableObstacles(DummyState state)
        {
            Player dummy = state.DummyPlayer;
            if(Physics.Raycast(dummy.Position + (Vector3.up * 0.2f), dummy.Transform.forward, 1f, EnvironmentMask))
            {
                if(!Physics.Raycast(dummy.Position + (Vector3.up * 1.2f), dummy.Transform.forward, 1.2f, EnvironmentMask))
                {
                    MovementRoutines.JumpAnimation(dummy, state.IndividualConfig.JumpHeight, state.IndividualConfig.JumpDuration);
                }
            }
        }

        private static Vector3 FindCover(Player dummy, Vector3 threatPosition)
        {
            for (int i = 0; i < 10; i++)
            {
                Vector3 randomDirection = Random.onUnitSphere;
                randomDirection.y = 0;
                Vector3 potentialCoverPos = dummy.Position + randomDirection.normalized * Random.Range(5f, 15f);

                if (Physics.Linecast(potentialCoverPos + Vector3.up, threatPosition + Vector3.up, EnvironmentMask))
                {
                    return potentialCoverPos;
                }
            }
            return dummy.Position + (dummy.Position - threatPosition).normalized * 15f;
        }

        private static bool HasLineOfSight(Player dummy, Player target) => Physics.Raycast(dummy.CameraTransform.position, (target.Position - dummy.CameraTransform.position).normalized, out RaycastHit hit, 500f, PlayerShootableMask) && hit.transform.root == target.Transform.root;
    }
}