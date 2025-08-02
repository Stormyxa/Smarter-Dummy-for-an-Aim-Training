using CommandSystem;
using Exiled.API.Features;
using Exiled.API.Features.Items;
using Exiled.Events.EventArgs.Player;
using Exiled.API.Interfaces;
using MEC;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using PlayerRoles;
using Exiled.API.Enums;
using Exiled.API.Features.Pickups;
using Exiled.API.Features.Roles;
using Exiled.Events.EventArgs.Server;
using Exiled.Permissions.Extensions;
using PlayerRoles.FirstPersonControl;
using Respawning;
using Ragdoll = Exiled.API.Features.Ragdoll;
using Random = UnityEngine.Random;
using Firearm = Exiled.API.Features.Items.Firearm;
using InventorySystem.Items.Firearms.Modules;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Attachments;

namespace Dboy
{
    #region Data Classes & Enums

    public class PlayerStats
    {
        public int Hits { get; set; }
        public int Shots { get; set; }
    }
    
    public class DummyConfig
    {
        public float MovementDistance { get; set; } = 4f;
        public float MovementSpeed { get; set; } = 5.35f;
        public float WaitTime { get; set; } = 0f;
        public List<float> ImpulseSpeedKeys { get; set; } = new List<float> { 1.6f, 3.9f, 5.35f };
        public bool ImpulseUseGradient { get; set; } = false;
        public int ImpulseFrequency { get; set; } = 3;
        public float JumpHeight { get; set; } = 0.9f;
        public float JumpDuration { get; set; } = 0.5f;
        public int JumpFrequency { get; set; } = 0;
        public float JumpFrequencyTimeframe { get; set; } = 0f;
    }

    public enum MovementPath
    {
        SideToSide = 1, ForwardBack = 2, SideToSideJump = 3, ForwardBackJump = 4,
        RealisticAim = 5, SpazAim = 6, Juke = 7, ZigZag = 8
    }

    public class DummyState
    {
        public Player DummyPlayer { get; set; }
        public Vector3 StartPosition { get; set; }
        public CoroutineHandle MovementCoroutine { get; set; }
        public CoroutineHandle RecoilCoroutine { get; set; }
        public CoroutineHandle ImpulseCoroutine { get; set; }
        public CoroutineHandle JumpCoroutine { get; set; }
        public CoroutineHandle LookAtPlayerCoroutine { get; set; }
        public CoroutineHandle DuelCoroutine { get; set; }
        public DummyConfig IndividualConfig { get; set; }
        public MovementPath Path { get; set; }
        public MovementPath? PendingPath { get; set; } = null;
        public bool IsImpulsive { get; set; } = false;
        public bool IsRecoilEnabled { get; set; } = false;
        public bool IsLookingAtPlayer { get; set; } = false;
        public bool IsDueling { get; set; } = false;
        public int DuelDifficulty { get; set; } = 2;
        public float DuelSpottingCooldown { get; set; } = 1f;
        public float CurrentSpeed { get; set; }
        public bool IsActive { get; set; } = true;
        
        public bool IsInfinitelyRespawning { get; set; } = false;
        public float RespawnCooldown { get; set; } = 3f;
        public RoleTypeId OriginalRole { get; set; }
        public string OriginalName { get; set; }
        public Vector3 LastDeathLocation { get; set; }
        public Vector3 OriginalScale { get; set; }
        public List<ItemType> OriginalInventory { get; set; } = new List<ItemType>();
        public ItemType OriginalCurrentItem { get; set; } = ItemType.None;
    }
    
    public class PlayerRespawnState
    {
        public float Cooldown { get; set; } = 5f;
    }
    #endregion

    public class DboyPlugin : Plugin<Config>
    {
        public override string Name => "DboyAimTrainerSuite";
        public override string Author => "kitten";
        public override Version Version => new Version(13, 0, 2);

        public static DboyPlugin Singleton { get; private set; }
        public static readonly Dictionary<int, DummyState> ControlledDummies = new Dictionary<int, DummyState>();
        public static readonly Dictionary<int, PlayerRespawnState> RespawningPlayers = new Dictionary<int, PlayerRespawnState>();

        public static readonly HashSet<int> InfiniteAmmoPlayers = new HashSet<int>();
        public static readonly HashSet<int> InfiniteMagPlayers = new HashSet<int>();
        private readonly Dictionary<int, byte> _ammoToRestoreOnReload = new Dictionary<int, byte>();
        
        public static readonly Dictionary<int, CoroutineHandle> InfiniteStaminaCoroutines = new Dictionary<int, CoroutineHandle>();
        public static readonly Dictionary<int, PlayerStats> PlayerStatistics = new Dictionary<int, PlayerStats>();
        public static readonly Dictionary<int, CoroutineHandle> StatsCoroutines = new Dictionary<int, CoroutineHandle>();

        private CoroutineHandle _cleanerCoroutine;
        private bool _isCleaning = false;
        private bool _respawnsDisabled = false;
        private bool _isSettingUpLoadout = false;
        
        public override void OnEnabled()
        {
            Singleton = this;
            Exiled.Events.Handlers.Player.Dying += OnDying;
            Exiled.Events.Handlers.Player.Shot += OnShot;
            Exiled.Events.Handlers.Player.Hurting += OnHurting;
            Exiled.Events.Handlers.Player.ReloadingWeapon += OnReloadingWeapon;
            Exiled.Events.Handlers.Player.ReloadedWeapon += OnReloadedWeapon;
            Exiled.Events.Handlers.Player.Died += OnPlayerDied;
            Exiled.Events.Handlers.Player.ChangingRole += OnChangingRole;
            Exiled.Events.Handlers.Player.Left += OnPlayerLeft;
            Exiled.Events.Handlers.Server.RoundStarted += OnRoundStarted;
            Exiled.Events.Handlers.Player.DroppingItem += OnDroppingItem;
            Exiled.Events.Handlers.Player.ChangingItem += OnChangingItem;
            
            ToggleMapCleaner();
            
            Log.Info($"DboyAimTrainerSuite v{Version} has been enabled.");
            base.OnEnabled();
        }

        public override void OnDisabled()
        {
            Exiled.Events.Handlers.Player.Dying -= OnDying;
            Exiled.Events.Handlers.Player.Shot -= OnShot;
            Exiled.Events.Handlers.Player.Hurting -= OnHurting;
            Exiled.Events.Handlers.Player.ReloadingWeapon -= OnReloadingWeapon;
            Exiled.Events.Handlers.Player.ReloadedWeapon -= OnReloadedWeapon;
            Exiled.Events.Handlers.Player.Died -= OnPlayerDied;
            Exiled.Events.Handlers.Player.ChangingRole -= OnChangingRole;
            Exiled.Events.Handlers.Player.Left -= OnPlayerLeft;
            Exiled.Events.Handlers.Server.RoundStarted -= OnRoundStarted;
            Exiled.Events.Handlers.Player.DroppingItem -= OnDroppingItem;
            Exiled.Events.Handlers.Player.ChangingItem -= OnChangingItem;
            
            InfiniteAmmoPlayers.Clear();
            InfiniteMagPlayers.Clear();
            _ammoToRestoreOnReload.Clear();
            
            foreach (var coroutine in InfiniteStaminaCoroutines.Values)
                Timing.KillCoroutines(coroutine);
            InfiniteStaminaCoroutines.Clear();
            
            foreach (var coroutine in StatsCoroutines.Values)
                Timing.KillCoroutines(coroutine);
            StatsCoroutines.Clear();
            PlayerStatistics.Clear();

            foreach (var state in ControlledDummies.Values)
                Timing.KillCoroutines(state.MovementCoroutine, state.RecoilCoroutine, state.ImpulseCoroutine, state.JumpCoroutine, state.LookAtPlayerCoroutine, state.DuelCoroutine);
            ControlledDummies.Clear();
            RespawningPlayers.Clear();

            Timing.KillCoroutines(_cleanerCoroutine);
            _isCleaning = false;
            
            if(_respawnsDisabled)
                Respawn.ResumeWaves();

            Singleton = null;
            base.OnDisabled();
        }
        
        public void ToggleRespawnWaves(bool forceDisable = false)
        {
            if (forceDisable)
            {
                if (!_respawnsDisabled)
                {
                    _respawnsDisabled = true;
                    Respawn.PauseWaves();
                }
                return;
            }

            _respawnsDisabled = !_respawnsDisabled;
            if (_respawnsDisabled)
            {
                Respawn.PauseWaves();
            }
            else
            {
                Respawn.ResumeWaves();
            }
        }
        
        public bool AreRespawnsDisabled() => _respawnsDisabled;

        #region Event Handlers
        private void OnRoundStarted()
        {
            Round.IsLocked = true;
            Warhead.IsLocked = true;
            Map.IsDecontaminationEnabled = false;
            ToggleRespawnWaves(true);
            
            RespawningPlayers.Clear();
            foreach (Player player in Player.List)
            {
                if (player.IsNPC) continue;
                SetupPlayerForTraining(player);
                if (!RespawningPlayers.ContainsKey(player.Id))
                {
                    RespawningPlayers.Add(player.Id, new PlayerRespawnState());
                }
                if (!InfiniteMagPlayers.Contains(player.Id))
                {
                    InfiniteMagPlayers.Add(player.Id);
                }
            }
            Log.Info("Default settings applied: Player Respawn (ON), Infinite Mags (ON)");
        }
        
        private void SetupPlayerForTraining(Player player)
        {
            player.Role.Set(RoleTypeId.NtfSpecialist, RoleSpawnFlags.UseSpawnpoint);
            
            Timing.CallDelayed(0.5f, () =>
            {
                player.IsGodModeEnabled = true;
                player.IsNoclipPermitted = true;
                if (player.Role is FpcRole fpcRole)
                    fpcRole.IsNoclipEnabled = true;
                player.IsBypassModeEnabled = true;
                
                foreach (AmmoType ammoType in Enum.GetValues(typeof(AmmoType)))
                {
                    if (ammoType == AmmoType.None) continue;
                    player.SetAmmoLimit(ammoType, 25255);
                }

                player.ClearItems();
                
                var weaponLoadout = new List<ItemType>
                {
                    ItemType.GunE11SR, ItemType.GunCrossvec, ItemType.GunFSP9, ItemType.GunLogicer,
                    ItemType.GunCOM18, ItemType.GunRevolver, ItemType.GunAK, ItemType.GunFRMG0, ItemType.GunShotgun,
                    ItemType.Medkit, ItemType.Painkillers, ItemType.Adrenaline
                };
                
                _isSettingUpLoadout = true;
                foreach (var weapon in weaponLoadout)
                {
                    player.AddItem(weapon);
                }
                _isSettingUpLoadout = false;
                
                foreach (AmmoType ammoType in Enum.GetValues(typeof(AmmoType)))
                {
                    if(ammoType == AmmoType.None) continue;
                    player.AddAmmo(ammoType, 500);
                }
                Log.Info($"Set up {player.Nickname} for training.");
            });
        }
        
        private void OnDroppingItem(DroppingItemEventArgs ev)
        {
            if (_isSettingUpLoadout)
            {
                ev.IsAllowed = false;
                return;
            }

            if (ev.Item is Exiled.API.Features.Items.Ammo && RespawningPlayers.ContainsKey(ev.Player.Id))
            {
                ev.IsAllowed = false;
            }
        }
        
        private void OnChangingItem(ChangingItemEventArgs ev)
        {
            if (ev.Player.IsNPC) return;

            foreach (AmmoType ammoType in Enum.GetValues(typeof(AmmoType)))
            {
                if (ammoType == AmmoType.None) continue;
                ev.Player.SetAmmoLimit(ammoType, 25255);
            }
        }

        private void OnHurting(HurtingEventArgs ev)
        {
            if(ev.Attacker != null && ev.Player != null && ev.Player.IsNPC && ControlledDummies.ContainsKey(ev.Player.Id))
            {
                if (PlayerStatistics.TryGetValue(ev.Attacker.Id, out PlayerStats stats))
                {
                    stats.Hits++;
                }
            }
        }

        private void OnShot(ShotEventArgs ev)
        {
            if (PlayerStatistics.ContainsKey(ev.Player.Id))
            {
                PlayerStatistics[ev.Player.Id].Shots++;
            }
            
            if (InfiniteAmmoPlayers.Contains(ev.Player.Id) && ev.Firearm != null)
            {
                ev.Firearm.MagazineAmmo++;
            }
        }

        private void OnReloadingWeapon(ReloadingWeaponEventArgs ev)
        {
            if (!InfiniteMagPlayers.Contains(ev.Player.Id) || ev.Firearm == null) return;
            
            ushort reserveAmmo = ev.Player.GetAmmo(ev.Firearm.AmmoType);
            
            int ammoInMag = ev.Firearm.MagazineAmmo;
            int magCapacity = ev.Firearm.MaxMagazineAmmo;

            int needed = magCapacity - ammoInMag;
            byte amountToReload = (byte)Mathf.Min(needed, reserveAmmo);

            if (amountToReload > 0)
                _ammoToRestoreOnReload[ev.Player.Id] = amountToReload;
        }

        private void OnReloadedWeapon(ReloadedWeaponEventArgs ev)
        {
            if (_ammoToRestoreOnReload.TryGetValue(ev.Player.Id, out byte toRestore))
            {
                ev.Player.AddAmmo(ev.Firearm.AmmoType, toRestore);
                _ammoToRestoreOnReload.Remove(ev.Player.Id);
            }
        }
        
        private void CleanUpPlayer(Player player)
        {
            if (player == null) return;
            InfiniteAmmoPlayers.Remove(player.Id);
            InfiniteMagPlayers.Remove(player.Id);
            RespawningPlayers.Remove(player.Id);
            
            if (InfiniteStaminaCoroutines.TryGetValue(player.Id, out CoroutineHandle staminaCoroutine))
            {
                Timing.KillCoroutines(staminaCoroutine);
                InfiniteStaminaCoroutines.Remove(player.Id);
            }
            if (StatsCoroutines.TryGetValue(player.Id, out CoroutineHandle statsCoroutine))
            {
                Timing.KillCoroutines(statsCoroutine);
                StatsCoroutines.Remove(player.Id);
            }
            
            _ammoToRestoreOnReload.Remove(player.Id);
        }

        private void OnPlayerDied(DiedEventArgs ev) => CleanUpPlayer(ev.Player);
        private void OnPlayerLeft(LeftEventArgs ev) => CleanUpPlayer(ev.Player);
        private void OnChangingRole(ChangingRoleEventArgs ev) => CleanUpPlayer(ev.Player);
        
        private void OnDying(DyingEventArgs ev)
        {
            if (ev.Player == null) return;
            
            if (!ev.Player.IsNPC && RespawningPlayers.TryGetValue(ev.Player.Id, out var playerState))
            {
                ev.IsAllowed = false;
                Player player = ev.Player;
                
                Timing.CallDelayed(playerState.Cooldown, () =>
                {
                    if (player == null || !player.IsConnected) return;
                    player.Health = player.MaxHealth;
                });
                return;
            }

            if (ev.Player.IsNPC && ControlledDummies.TryGetValue(ev.Player.Id, out DummyState dummyState) && dummyState.IsInfinitelyRespawning)
            {
                ev.IsAllowed = false; 

                dummyState.LastDeathLocation = ev.Player.Position;
                dummyState.OriginalInventory = ev.Player.Items.Select(i => i.Type).ToList();
                dummyState.OriginalCurrentItem = ev.Player.CurrentItem?.Type ?? ItemType.None;

                Timing.KillCoroutines(dummyState.MovementCoroutine, dummyState.RecoilCoroutine, dummyState.ImpulseCoroutine, dummyState.JumpCoroutine, dummyState.LookAtPlayerCoroutine, dummyState.DuelCoroutine);
                
                Timing.RunCoroutine(RespawnDummyCoroutine(dummyState));
            }
        }
        
        public void ToggleMapCleaner()
        {
            _isCleaning = !_isCleaning;
            if (_isCleaning)
            {
                _cleanerCoroutine = Timing.RunCoroutine(MapCleanerCoroutine());
            }
            else
            {
                Timing.KillCoroutines(_cleanerCoroutine);
            }
        }
        
        public bool IsCleanerActive() => _isCleaning;
        
        private IEnumerator<float> MapCleanerCoroutine()
        {
            while (_isCleaning)
            {
                try
                {
                    foreach (var pickup in Pickup.List.ToList())
                        pickup.Destroy();
                    
                    foreach (var ragdoll in Ragdoll.List.ToList())
                        ragdoll.Destroy();
                }
                catch (Exception e)
                {
                    Log.Error($"Error in MapCleanerCoroutine: {e}");
                }
                
                yield return Timing.WaitForSeconds(5f);
            }
        }
        
        private IEnumerator<float> RespawnDummyCoroutine(DummyState state)
        {
            state.DummyPlayer.Role.Set(RoleTypeId.Spectator);

            yield return Timing.WaitForSeconds(state.RespawnCooldown);

            if (state.DummyPlayer == null || !state.DummyPlayer.IsConnected)
            {
                Log.Warn("Dummy disconnected during respawn cooldown. Aborting respawn.");
                if(ControlledDummies.ContainsKey(state.DummyPlayer.Id))
                    ControlledDummies.Remove(state.DummyPlayer.Id);
                yield break;
            }

            state.DummyPlayer.Role.Set(state.OriginalRole, RoleSpawnFlags.None);
            
            yield return Timing.WaitForOneFrame;

            try
            {
                state.DummyPlayer.Position = state.LastDeathLocation;
                state.DummyPlayer.Scale = state.OriginalScale;
                state.DummyPlayer.Health = state.DummyPlayer.MaxHealth;
                
                state.DummyPlayer.ClearItems();
                foreach(var itemType in state.OriginalInventory)
                {
                    state.DummyPlayer.AddItem(itemType);
                }
                
                foreach (AmmoType ammoType in Enum.GetValues(typeof(AmmoType)))
                {
                    if(ammoType == AmmoType.None) continue;
                    state.DummyPlayer.AddAmmo(ammoType, 500);
                }

                var itemToHold = state.DummyPlayer.Items.FirstOrDefault(i => i.Type == state.OriginalCurrentItem);
                if(itemToHold != null)
                {
                    state.DummyPlayer.CurrentItem = itemToHold;
                }
            }
            catch (Exception e)
            {
                Log.Error($"Failed to revive dummy during state restoration: {e}");
            }

            yield return Timing.WaitForOneFrame;
            
            if (!state.IsDueling)
                CommandHelpers.RestartMovement(state);

            if (state.IsRecoilEnabled)
                state.RecoilCoroutine = Timing.RunCoroutine(MovementRoutines.RecoilCoroutine(state.DummyPlayer));
            if (state.IsImpulsive)
                state.ImpulseCoroutine = Timing.RunCoroutine(MovementRoutines.ImpulseCoroutine(state));
            if (state.IsLookingAtPlayer)
                state.LookAtPlayerCoroutine = Timing.RunCoroutine(MovementRoutines.LookAtPlayerCoroutine(state));
            if (state.IsDueling)
            {
                InfiniteMagPlayers.Add(state.DummyPlayer.Id); 
                state.DuelCoroutine = Timing.RunCoroutine(DummyAI.DuelCoroutine(state));
            }

            Log.Debug($"Revived dummy {state.DummyPlayer.Id}. All settings restored.");
        }
        #endregion
    }

    public class Config : IConfig
    {
        public bool IsEnabled { get; set; } = true;
        public bool Debug { get; set; } = false;
        public float MovementDistance { get; set; } = 4f;
        public float MovementSpeed { get; set; } = 3f;
        public float WaitTime { get; set; } = 0.5f;
    }

    #region Commands
    public static class CommandHelpers
    {
        public static bool TryGetDummy(string argument, out Player dummy, out string response)
        {
            dummy = Player.Get(argument);
            if (dummy == null)
            {
                response = $"Player '{argument}' not found.";
                return false;
            }
            if (!dummy.IsNPC)
            {
                response = $"Player '{dummy.Nickname}' is not an NPC.";
                dummy = null;
                return false;
            }
            response = string.Empty;
            return true;
        }

        public static void RestartMovement(DummyState state)
        {
            if (!state.IsDueling) 
            {
                Timing.KillCoroutines(state.MovementCoroutine, state.JumpCoroutine);
                state.StartPosition = state.DummyPlayer.Position;
                state.PendingPath = null;
                state.MovementCoroutine = Timing.RunCoroutine(MovementRoutines.MasterMoveCoroutine(state));
            }
        }
        
        public static void TransferAttachments(Player source, Player target)
        {
            if (source?.CurrentItem is not Firearm sourceFirearm) return;
    
            var targetFirearm = target.Items.FirstOrDefault(i => i.Type == sourceFirearm.Type) as Firearm;
            if (targetFirearm == null)
            {
                Log.Debug($"Dummy {target.Nickname} does not have a {sourceFirearm.Type} to apply attachments to.");
                return;
            }
    
            try
            {
                var attachmentCode = sourceFirearm.Base.GetCurrentAttachmentsCode();
                targetFirearm.Base.ApplyAttachmentsCode(attachmentCode, true);
                Log.Info($"Transferred attachments from {source.Nickname} to {target.Nickname} for {sourceFirearm.Type}.");
            }
            catch (Exception e)
            {
                Log.Error($"Failed to transfer attachments: {e}");
            }
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DHelpCommand : ICommand
    {
        public string Command => "dhelp";
        public string[] Aliases => new string[] { "dmhelp", "dmh", "dh" };
        public string Description => "Help for the Dboy Aim Trainer Suite.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"--- Dboy Aim Trainer Suite (v{DboyPlugin.Singleton.Version}) ---");
            sb.AppendLine("dhelp - Shows this help message.");
            sb.AppendLine("dpaths - Lists all available movement paths.");
            sb.AppendLine("--- Dummy Control ---");
            sb.AppendLine("dmr <id> - [Run] Activates a dummy. Spawns on you by default (first time only).");
            sb.AppendLine("dmk <id> - [Kill] Deactivates a dummy's movement (settings are saved).");
            sb.AppendLine("dmp <id> <path#> - [Path] Queues a new movement path for a dummy.");
            sb.AppendLine("dmpl <id|all> - [Player Look] Toggles the dummy looking at the nearest player.");
            sb.AppendLine("dmd <id|all> [delay] [diff] - [Duel] Toggles dummy shooting mode. Delay(s), Diff(1-3).");
            sb.AppendLine("dmc <id> <speed|dist|wait> <value> - [Config] Changes settings LIVE.");
            sb.AppendLine("dmj <id> <height> [duration] - [Jump] Sets jump height and duration.");
            sb.AppendLine("dmj <id> <frequency|frq> <jumps> <seconds> - Sets jump frequency. Use 0 0 to disable.");
            sb.AppendLine("dmrecoil <id> - [Recoil] Toggles realistic recoil simulation.");
            sb.AppendLine("dmip <id> - Toggles impulsive movement on/off.");
            sb.AppendLine("dmip <id> <speeds> <freq> <gradient> - Configures impulse. Ex: dmip 1 1,5,2 2 true");
            sb.AppendLine(" -> <speeds>: Comma-separated speeds (e.g., 1,5,2).");
            sb.AppendLine(" -> <freq>: How fast to change speeds (1-3).");
            sb.AppendLine(" -> <gradient>: 'true' for smooth speed changes, 'false' for instant.");
            sb.AppendLine("dmres <id|all> - [Reset] Resets one or all dummies to their default settings.");
            sb.AppendLine("dmsync <id> - [Sync] Forcefully restarts a dummy's movement path.");
            sb.AppendLine("dmsop <dummyID> [playerID] - [Spawn On Player] Teleports dummy to a player.");
            sb.AppendLine("dmga <dummyID> <playerID> - [Gun Attachments] Dummy copies attachments from player.");
            sb.AppendLine("--- Utility Commands ---");
            sb.AppendLine("infclean - Toggles automatic cleaning of items/corpses from the map.");
            sb.AppendLine("dminfr <id|all> [cooldown] - Toggles infinite respawn for a dummy. Default cooldown is 3s.");
            sb.AppendLine("dmpr <playerID|all> [cooldown] - Toggles infinite respawn for a real player.");
            sb.AppendLine("togglerespawn - Toggles MTF and Chaos respawn waves ON/OFF.");
            sb.AppendLine("dwstats [id|all] [ref] - Shows/Hides a Hit/Shot counter. 'ref' resets stats.");
            sb.AppendLine("infmag <player id|all|dummy id> - Toggles infinite magazines.");
            sb.AppendLine("infammo <player id|all|dummy id> - Toggles infinite ammo (no reloading required).");
            sb.AppendLine("infstamina <player id|all> - Toggles infinite stamina for running.");

            response = sb.ToString();
            return true;
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DPathsCommand : ICommand
    {
        public string Command => "dpaths";
        public string[] Aliases => new string[] { "dmpaths", "dmpath", "dpath", "dmps" };
        public string Description => "Lists all available movement paths for dummies.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            var sb = new StringBuilder("Available Movement Paths:\n");
            foreach (MovementPath path in Enum.GetValues(typeof(MovementPath)))
                sb.AppendLine($"{(int)path}: {path}");
            response = sb.ToString();
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmrCommand : ICommand
    {
        public string Command => "dmr";
        public string[] Aliases => new[] { "rund" };
        public string Description => "Makes a specified dummy start moving, using saved settings if available.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1) { response = "Usage: dmr <DummyID>"; return false; }
            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;
            
            Player senderPlayer = Player.Get(sender);

            if (DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state))
            {
                if (state.IsActive)
                {
                    response = $"Dummy {dummy.Id} is already active.";
                    return false;
                }
                state.IsActive = true;
                CommandHelpers.RestartMovement(state);
                response = $"Reactivated dummy {dummy.Id} with saved settings.";
                return true;
            }
            
            dummy.Position = senderPlayer.Position;
            dummy.Rotation = senderPlayer.Rotation;

            var newState = new DummyState
            {
                DummyPlayer = dummy, Path = MovementPath.SideToSide,
                IndividualConfig = new DummyConfig(), 
                CurrentSpeed = new DummyConfig().MovementSpeed, IsActive = true,
                IsInfinitelyRespawning = true,
                OriginalRole = dummy.Role.Type,
                OriginalName = dummy.Nickname,
                OriginalScale = dummy.Scale,
                OriginalInventory = dummy.Items.Select(i => i.Type).ToList(),
                OriginalCurrentItem = dummy.CurrentItem?.Type ?? ItemType.None,
            };
            
            DboyPlugin.ControlledDummies.Add(dummy.Id, newState);
            DboyPlugin.InfiniteMagPlayers.Add(dummy.Id); 
            CommandHelpers.RestartMovement(newState);
            response = $"Activated new dummy {dummy.Id} and moved it to your position. Path: SideToSide. Infinite respawn & mags are ON.";
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmkCommand : ICommand
    {
        public string Command => "dmk";
        public string[] Aliases => new[] { "killdummy" };
        public string Description => "Stops a dummy's movement but preserves its settings.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1) { response = "Usage: dmk <DummyID>"; return false; }
            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;
            if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state)) { response = "This dummy is not controlled."; return false; }
            
            if (!state.IsActive)
            {
                response = $"Dummy {dummy.Id} is already inactive.";
                return false;
            }
            
            Timing.KillCoroutines(state.MovementCoroutine, state.RecoilCoroutine, state.ImpulseCoroutine, state.JumpCoroutine, state.LookAtPlayerCoroutine, state.DuelCoroutine);
            state.IsActive = false;
            response = $"Deactivated dummy {dummy.Id}. Its settings are saved. Use 'dmr' to reactivate.";
            return true;
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmpCommand : ICommand
    {
        public string Command => "dmp";
        public string[] Aliases => new string[] { };
        public string Description => "Changes the movement path for a dummy after its current cycle completes.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 2) { response = "Usage: dmp <id> <path#>"; return false; }
            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;
            if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state)) { response = "This dummy is not controlled."; return false; }
            if (!Enum.TryParse(arguments.At(1), out MovementPath path) || !Enum.IsDefined(typeof(MovementPath), path))
            {
                response = "Invalid path number. Use 'dpaths' to see a list.";
                return false;
            }

            if (!state.IsActive)
            {
                state.Path = path;
                state.PendingPath = null;
                response = $"Dummy {dummy.Id} is inactive. Path set to {path}. Use 'dmr' to start.";
                return true;
            }

            state.PendingPath = path;
            response = $"Queued path change for dummy {dummy.Id} to {path}. It will switch after its current movement loop.";
            return true;
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmSyncCommand : ICommand
    {
        public string Command => "dmsync";
        public string[] Aliases => new string[] { };
        public string Description => "Forcefully resynchronizes a stuck or broken dummy.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1) { response = "Usage: dmsync <id>"; return false; }
            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;
            if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state)) { response = "This dummy is not controlled."; return false; }

            state.IsActive = true;
            CommandHelpers.RestartMovement(state);
            response = $"Forcefully resynced dummy {dummy.Id}. Restarting its current path from its new location.";
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmresCommand : ICommand
    {
        public string Command => "dmres";
        public string[] Aliases => new string[] { };
        public string Description => "Resets a dummy or all dummies to the default configuration.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1) { response = "Usage: dmres <id|all>"; return false; }

            string target = arguments.At(0);
            if (target.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                int count = DboyPlugin.ControlledDummies.Count;
                if (count == 0) { response = "No controlled dummies to reset."; return true; }
                
                foreach (var dummyState in DboyPlugin.ControlledDummies.Values.ToList())
                    ResetStateToDefault(dummyState);
                
                response = $"Reset all {count} dummies to their default settings.";
                return true;
            }

            if (!CommandHelpers.TryGetDummy(target, out Player dummy, out response)) return false;
            if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state)) { response = "This dummy is not controlled."; return false; }

            ResetStateToDefault(state);
            response = $"Dummy {dummy.Id} has been reset to default settings.";
            return true;
        }

        private void ResetStateToDefault(DummyState state)
        {
            Timing.KillCoroutines(state.MovementCoroutine, state.RecoilCoroutine, state.ImpulseCoroutine, state.JumpCoroutine, state.LookAtPlayerCoroutine, state.DuelCoroutine);
            
            var newConfig = new DummyConfig();
            
            state.IsImpulsive = false;
            state.IsRecoilEnabled = false;
            state.IsLookingAtPlayer = false;
            state.IsDueling = false;
            state.CurrentSpeed = newConfig.MovementSpeed;
            state.Path = MovementPath.SideToSide;
            state.PendingPath = null;
            state.IsActive = true;
            
            state.IsInfinitelyRespawning = false;
            
            state.DummyPlayer.Role.Set(RoleTypeId.ClassD, RoleSpawnFlags.None);
            state.OriginalRole = RoleTypeId.ClassD;

            state.IndividualConfig = newConfig;
            
            CommandHelpers.RestartMovement(state);
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmsopCommand : ICommand
    {
        public string Command => "dmsop";
        public string[] Aliases => new[] { "dummyspawn" };
        public string Description => "Teleports a dummy to a player's location.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1)
            {
                response = "Usage: dmsop <dummyID> [targetPlayerID]";
                return false;
            }

            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;

            Player targetPlayer;
            if (arguments.Count > 1)
            {
                targetPlayer = Player.Get(arguments.At(1));
                if (targetPlayer == null)
                {
                    response = $"Target player '{arguments.At(1)}' not found.";
                    return false;
                }
            }
            else
            {
                targetPlayer = Player.Get(sender);
                if (targetPlayer == null)
                {
                    response = "Command sender is not a player.";
                    return false;
                }
            }
            
            dummy.Position = targetPlayer.Position;
            dummy.Rotation = Quaternion.Euler(0, targetPlayer.Rotation.eulerAngles.y, 0);

            if (DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state))
            {
                state.StartPosition = dummy.Position;
            }

            response = $"Teleported dummy {dummy.Id} to {targetPlayer.Nickname}'s location.";
            return true;
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmgaCommand : ICommand
    {
        public string Command => "dmga";
        public string[] Aliases => new[] { "dummygunattachments" };
        public string Description => "Makes a dummy copy the attachments from a player's current weapon.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 2)
            {
                response = "Usage: dmga <dummyID> <sourcePlayerID>";
                return false;
            }
            
            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;

            Player sourcePlayer = Player.Get(arguments.At(1));
            if (sourcePlayer == null)
            {
                response = $"Source player '{arguments.At(1)}' not found.";
                return false;
            }

            if (sourcePlayer.CurrentItem is not Firearm sourceFirearm)
            {
                response = $"{sourcePlayer.Nickname} is not holding a firearm.";
                return false;
            }

            CommandHelpers.TransferAttachments(sourcePlayer, dummy);
            
            response = $"Attempted to transfer attachments for {sourceFirearm.Type} from {sourcePlayer.Nickname} to dummy {dummy.Id}.";
            return true;
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class InfCleanCommand : ICommand
    {
        public string Command => "infclean";
        public string[] Aliases => new string[] {};
        public string Description => "Toggles the automatic map cleaner for items and corpses.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            DboyPlugin.Singleton.ToggleMapCleaner();
            response = DboyPlugin.Singleton.IsCleanerActive()
                ? "Automatic map cleaner has been ENABLED."
                : "Automatic map cleaner has been DISABLED.";
            return true;
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class ToggleRespawnCommand : ICommand
    {
        public string Command => "togglerespawn";
        public string[] Aliases => new[] { "disablerespawn", "enablerespawn" };
        public string Description => "Toggles MTF and Chaos respawn waves ON/OFF for the round.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            DboyPlugin.Singleton.ToggleRespawnWaves();
            response = DboyPlugin.Singleton.AreRespawnsDisabled()
                ? "All team respawn waves have been DISABLED."
                : "All team respawn waves have been ENABLED.";
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmInfrCommand : ICommand
    {
        public string Command => "dminfr";
        public string[] Aliases => new[] { "dummyrespawn" };
        public string Description => "Toggles infinite respawn for a specific dummy or all dummies.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1)
            {
                response = "Usage: dminfr <id|all> [cooldown_seconds]";
                return false;
            }

            string target = arguments.At(0);
            
            if (target.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                bool newState = !DboyPlugin.ControlledDummies.Values.Any(d => d.IsInfinitelyRespawning);
                foreach (var dummyState in DboyPlugin.ControlledDummies.Values)
                {
                    ToggleRespawn(dummyState, newState, arguments);
                }
                response = $"Toggled infinite respawn {(newState ? "ON" : "OFF")} for all dummies.";
                return true;
            }

            if (!CommandHelpers.TryGetDummy(target, out Player dummy, out response)) return false;
            if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state))
            {
                response = "This dummy is not controlled.";
                return false;
            }

            bool toggledState = ToggleRespawn(state, !state.IsInfinitelyRespawning, arguments);
            response = $"Infinite respawn for dummy {dummy.Id} is now {(toggledState ? "ENABLED" : "DISABLED")}.";
            if(toggledState) response += $" Cooldown: {state.RespawnCooldown}s.";
            
            return true;
        }

        private bool ToggleRespawn(DummyState state, bool enable, ArraySegment<string> arguments)
        {
            state.IsInfinitelyRespawning = enable;
            if (enable && arguments.Count > 1 && float.TryParse(arguments.At(1), out float cooldown) && cooldown > 0)
            {
                state.RespawnCooldown = cooldown;
            }
            else if (enable)
            {
                state.RespawnCooldown = 3f;
            }
            return state.IsInfinitelyRespawning;
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmcCommand : ICommand
    {
        public string Command => "dmc";
        public string[] Aliases => new string[] { };
        public string Description => "Configures a dummy's movement parameters live.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 3) { response = "Usage: dmc <id> <speed|dist|wait> <value>"; return false; }
            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;
            if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state)) { response = "This dummy is not controlled."; return false; }
            if (!float.TryParse(arguments.At(2), out float value) || value < 0) { response = $"Invalid value: {arguments.At(2)}."; return false; }

            string setting = arguments.At(1).ToLower();
            switch (setting)
            {
                case "speed":
                    state.IndividualConfig.MovementSpeed = value;
                    if (!state.IsImpulsive) state.CurrentSpeed = value;
                    break;
                case "dist": state.IndividualConfig.MovementDistance = value; break;
                case "wait": state.IndividualConfig.WaitTime = value; break;
                default:
                    response = "Invalid setting. Use 'speed', 'dist', or 'wait'.";
                    return false;
            }
            response = $"Live-updated {setting} to {value} for dummy {dummy.Id}.";
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmjCommand : ICommand
    {
        public string Command => "dmj";
        public string[] Aliases => new[] { "jump" };
        public string Description => "Sets the jump height, duration, and frequency for a dummy.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 2) { response = "Usage: dmj <id> <height> [duration] OR dmj <id> <frequency|frq> <jumps> <seconds>"; return false; }
            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;
            if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state)) { response = "This dummy is not controlled."; return false; }

            string subCommand = arguments.At(1).ToLower();
            if (subCommand == "frequency" || subCommand == "frq")
            {
                if (arguments.Count < 4) { response = "Usage: dmj <id> <frequency|frq> <jumps> <seconds>"; return false; }
                if (!int.TryParse(arguments.At(2), out int jumps) || jumps < 0) { response = $"Invalid jump count: {arguments.At(2)}."; return false; }
                if (!float.TryParse(arguments.At(3), out float seconds) || seconds < 0) { response = $"Invalid time value: {arguments.At(3)}."; return false; }

                if (jumps == 0 || seconds == 0)
                {
                    state.IndividualConfig.JumpFrequency = 0;
                    state.IndividualConfig.JumpFrequencyTimeframe = 0;
                    response = $"Disabled jump frequency for dummy {dummy.Id}. Jumps will now be random.";
                }
                else
                {
                    state.IndividualConfig.JumpFrequency = jumps;
                    state.IndividualConfig.JumpFrequencyTimeframe = seconds;
                    response = $"Set jump frequency for dummy {dummy.Id} to {jumps} jumps per {seconds} seconds.";
                }
                return true;
            }

            if (!float.TryParse(arguments.At(1), out float height) || height < 0) { response = $"Invalid height: {arguments.At(1)}."; return false; }

            state.IndividualConfig.JumpHeight = height;
            if (arguments.Count > 2 && float.TryParse(arguments.At(2), out float duration) && duration > 0.1f)
            {
                state.IndividualConfig.JumpDuration = duration;
                response = $"Set dummy {dummy.Id} jump height to {height} and duration to {duration}.";
            }
            else
            {
                response = $"Set dummy {dummy.Id} jump height to {height}.";
            }
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmRecoilCommand : ICommand
    {
        public string Command => "dmrecoil";
        public string[] Aliases => new[] { "dmw" };
        public string Description => "Toggles the recoil simulation on a dummy.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1) { response = "Usage: dmrecoil <id>"; return false; }
            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;
            if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state)) { response = "This dummy is not controlled."; return false; }

            if (state.RecoilCoroutine.IsRunning)
            {
                Timing.KillCoroutines(state.RecoilCoroutine);
                state.IsRecoilEnabled = false;
                response = $"Recoil simulation disabled for dummy {dummy.Id}.";
            }
            else
            {
                state.RecoilCoroutine = Timing.RunCoroutine(MovementRoutines.RecoilCoroutine(dummy));
                state.IsRecoilEnabled = true;
                response = $"Recoil simulation enabled for dummy {dummy.Id}.";
            }
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmipCommand : ICommand
    {
        public string Command => "dmip";
        public string[] Aliases => new string[] { };
        public string Description => "Toggles or configures impulsive, variable-speed movement.";
        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1) { response = "Usage: dmip <id> [speeds freq gradient]"; return false; }
            if (!CommandHelpers.TryGetDummy(arguments.At(0), out Player dummy, out response)) return false;
            if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out DummyState state)) { response = "This dummy is not controlled."; return false; }

            if (arguments.Count == 1)
            {
                state.IsImpulsive = !state.IsImpulsive;
                if (state.IsImpulsive)
                {
                    Timing.KillCoroutines(state.ImpulseCoroutine);
                    state.ImpulseCoroutine = Timing.RunCoroutine(MovementRoutines.ImpulseCoroutine(state));
                    response = $"Impulsive movement ENABLED for dummy {dummy.Id}.";
                }
                else
                {
                    Timing.KillCoroutines(state.ImpulseCoroutine);
                    state.CurrentSpeed = state.IndividualConfig.MovementSpeed;
                    response = $"Impulsive movement DISABLED for dummy {dummy.Id}.";
                }
                return true;
            }
            
            if (arguments.Count < 4) { response = "Usage: dmip <id> <speeds> <freq> <gradient>. Example: dmip 1 1,5,2 2 true"; return false; }

            string[] speedStrings = arguments.At(1).Split(',');
            List<float> speedKeys = new List<float>();
            foreach (var s in speedStrings)
            {
                if (float.TryParse(s, out float speed) && speed >= 0)
                    speedKeys.Add(speed);
                else { response = $"Invalid speed value '{s}' in speed list."; return false; }
            }
            if (speedKeys.Count == 0) { response = "Speed list cannot be empty."; return false; }

            if (!int.TryParse(arguments.At(2), out int freq) || freq < 1 || freq > 3)
            {
                response = "Invalid frequency. Must be 1, 2, or 3."; return false;
            }

            if (!bool.TryParse(arguments.At(3), out bool gradient))
            {
                response = "Invalid gradient value. Must be 'true' or 'false'."; return false;
            }

            state.IndividualConfig.ImpulseSpeedKeys = speedKeys;
            state.IndividualConfig.ImpulseFrequency = freq;
            state.IndividualConfig.ImpulseUseGradient = gradient;
            
            response = $"Set impulse for dummy {dummy.Id}: Speeds ({string.Join(",", speedKeys)}), Freq ({freq}), Gradient ({gradient}). Use 'dmip {dummy.Id}' to activate/deactivate.";
            
            if (state.IsImpulsive)
            {
                Timing.KillCoroutines(state.ImpulseCoroutine);
                state.ImpulseCoroutine = Timing.RunCoroutine(MovementRoutines.ImpulseCoroutine(state));
                response += " (Live-restarted)";
            }
            
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmplCommand : ICommand 
    {
        public string Command => "dmpl";
        public string[] Aliases => new[] { "dummyplayerlook" };
        public string Description => "Toggles whether a dummy will always look at the nearest player.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1)
            {
                response = "Usage: dmpl <id|all>";
                return false;
            }

            string target = arguments.At(0);
            List<DummyState> targets = new List<DummyState>();

            if (target.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                if (!DboyPlugin.ControlledDummies.Any())
                {
                    response = "There are no active dummies to control.";
                    return true;
                }
                targets.AddRange(DboyPlugin.ControlledDummies.Values);
            }
            else
            {
                if (!CommandHelpers.TryGetDummy(target, out _, out response)) return false;
                if (!DboyPlugin.ControlledDummies.TryGetValue(Player.Get(target).Id, out DummyState state))
                {
                    response = "This dummy is not controlled.";
                    return false;
                }
                targets.Add(state);
            }

            int enabledCount = 0;
            int disabledCount = 0;

            foreach (var state in targets)
            {
                state.IsLookingAtPlayer = !state.IsLookingAtPlayer;
                if (state.IsLookingAtPlayer)
                {
                    Timing.KillCoroutines(state.LookAtPlayerCoroutine);
                    state.LookAtPlayerCoroutine = Timing.RunCoroutine(MovementRoutines.LookAtPlayerCoroutine(state));
                    enabledCount++;
                }
                else
                {
                    Timing.KillCoroutines(state.LookAtPlayerCoroutine);
                    disabledCount++;
                }
            }

            if (targets.Count == 1)
            {
                response = $"Player Look feature has been {(targets[0].IsLookingAtPlayer ? "ENABLED" : "DISABLED")} for dummy {targets[0].DummyPlayer.Id}.";
            }
            else
            {
                response = $"Toggled Player Look feature for {targets.Count} dummies. Enabled: {enabledCount}, Disabled: {disabledCount}.";
            }

            return true;
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmdCommand : ICommand
    {
        public string Command => "dmd";
        public string[] Aliases => new[] { "dummyduel" };
        public string Description => "Toggles a dummy's duel mode, making it shoot at players.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1) { response = "Usage: dmd <id|all> [spot_delay] [difficulty 1-3]"; return false; }
            
            string targetArg = arguments.At(0);

            List<DummyState> targetDummies = new List<DummyState>();
            if (targetArg.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                targetDummies.AddRange(DboyPlugin.ControlledDummies.Values);
                if (!targetDummies.Any())
                {
                    response = "No controlled dummies to command.";
                    return true;
                }
            }
            else
            {
                if (!CommandHelpers.TryGetDummy(targetArg, out Player dummy, out response)) return false;
                if (!DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out var state))
                {
                    response = "This dummy is not controlled.";
                    return false;
                }
                targetDummies.Add(state);
            }
            
            float spotDelay = arguments.Count > 1 && float.TryParse(arguments.At(1), out float d) ? d : 1.0f;
            int difficulty = arguments.Count > 2 && int.TryParse(arguments.At(2), out int f) ? Mathf.Clamp(f, 1, 3) : 2;
            Player senderPlayer = Player.Get(sender);

            int enabledCount = 0;
            int disabledCount = 0;
            
            foreach (var state in targetDummies)
            {
                if (state.IsDueling)
                {
                    // --- Disabling Duel Mode ---
                    state.IsDueling = false;
                    Timing.KillCoroutines(state.DuelCoroutine);
                    
                    state.IsLookingAtPlayer = false; 
                    Timing.KillCoroutines(state.LookAtPlayerCoroutine);
                    
                    DboyPlugin.InfiniteMagPlayers.Remove(state.DummyPlayer.Id);
                    CommandHelpers.RestartMovement(state); 
                    disabledCount++;
                }
                else
                {
                    // --- Enabling Duel Mode ---
                    if (state.DummyPlayer.CurrentItem is not Firearm firearm)
                    {
                        Log.Warn($"Dummy {state.DummyPlayer.Id} cannot duel without a firearm.");
                        continue;
                    }

                    if (firearm.Type == ItemType.GunRevolver || firearm.Type == ItemType.GunShotgun)
                    {
                         Log.Warn($"Dummy {state.DummyPlayer.Id} cannot duel with a {firearm.Type}.");
                        continue;
                    }

                    state.IsDueling = true;
                    state.DuelDifficulty = difficulty;
                    state.DuelSpottingCooldown = spotDelay;
                    
                    DboyPlugin.InfiniteMagPlayers.Add(state.DummyPlayer.Id);
                    
                    CommandHelpers.TransferAttachments(senderPlayer, state.DummyPlayer);

                    state.IsLookingAtPlayer = true;
                    Timing.KillCoroutines(state.LookAtPlayerCoroutine);
                    state.LookAtPlayerCoroutine = Timing.RunCoroutine(MovementRoutines.LookAtPlayerCoroutine(state));
                    
                    Timing.KillCoroutines(state.MovementCoroutine, state.DuelCoroutine); 
                    state.DuelCoroutine = Timing.RunCoroutine(DummyAI.DuelCoroutine(state));
                    enabledCount++;
                }
            }

            if (targetDummies.Count == 1)
            {
                response = $"Duel mode for dummy {targetDummies[0].DummyPlayer.Id} has been {(targetDummies[0].IsDueling ? "ENABLED with infinite mags" : "DISABLED")}.";
            }
            else
            {
                response = $"Toggled duel mode. Enabled: {enabledCount}, Disabled: {disabledCount}.";
            }

            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class DmprCommand : ICommand
    {
        public string Command => "dmpr";
        public string[] Aliases => new[] { "playerrespawn" };
        public string Description => "Toggles infinite respawn for a real player.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1)
            {
                response = "Usage: dmpr <playerID|all> [cooldown]";
                return false;
            }

            string targetArg = arguments.At(0);
            float cooldown = arguments.Count > 1 && float.TryParse(arguments.At(1), out float c) ? c : 5.0f;

            List<Player> targetPlayers = new List<Player>();
            if (targetArg.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                targetPlayers.AddRange(Player.List.Where(p => !p.IsNPC));
            }
            else
            {
                Player p = Player.Get(targetArg);
                if (p == null)
                {
                    response = "Player not found.";
                    return false;
                }
                if(p.IsNPC)
                {
                    response = "This command is for players, not dummies.";
                    return false;
                }
                targetPlayers.Add(p);
            }

            int enabledCount = 0;
            int disabledCount = 0;
            
            foreach (var p in targetPlayers)
            {
                if (DboyPlugin.RespawningPlayers.ContainsKey(p.Id))
                {
                    DboyPlugin.RespawningPlayers.Remove(p.Id);
                    disabledCount++;
                }
                else
                {
                    DboyPlugin.RespawningPlayers.Add(p.Id, new PlayerRespawnState { Cooldown = cooldown });
                    enabledCount++;
                }
            }

            if (targetPlayers.Count == 1)
            {
                response = $"Infinite respawn for {targetPlayers[0].Nickname} has been {(enabledCount > 0 ? "ENABLED" : "DISABLED")}.";
            }
            else
            {
                response = $"Toggled player respawn. Enabled for: {enabledCount}, Disabled for: {disabledCount}.";
            }
            
            return true;
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    [CommandHandler(typeof(GameConsoleCommandHandler))]
    public class InfAmmoCommand : ICommand
    {
        public string Command => "infammo";
        public string[] Aliases => new string[] { };
        public string Description => "Toggles infinite ammo (no reload) for a player or all players.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1)
            {
                response = "Usage: infammo <player id or name | all>";
                return false;
            }
            
            void GiveFullAmmo(Player p)
            {
                foreach (AmmoType ammoType in Enum.GetValues(typeof(AmmoType)))
                {
                    if(ammoType == AmmoType.None) continue;
                    p.AddAmmo(ammoType, 200);
                }
            }

            string targetArg = arguments.At(0);
            if (targetArg.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                List<Player> allTargets = Player.List.Where(p => !p.IsNPC).ToList();
                allTargets.AddRange(DboyPlugin.ControlledDummies.Values.Select(d => d.DummyPlayer));

                bool turnOn = !allTargets.Any(p => DboyPlugin.InfiniteAmmoPlayers.Contains(p.Id));
                foreach (Player p in allTargets)
                {
                    if (turnOn)
                    {
                        DboyPlugin.InfiniteAmmoPlayers.Add(p.Id);
                        GiveFullAmmo(p);
                    }
                    else DboyPlugin.InfiniteAmmoPlayers.Remove(p.Id);
                }
                response = $"Toggled infinite ammo {(turnOn ? "ON" : "OFF")} for all players and dummies.";
                return true;
            }

            Player player = Player.Get(targetArg);
            if (player == null)
            {
                response = $"Player not found: {targetArg}";
                return false;
            }

            if (DboyPlugin.InfiniteAmmoPlayers.Contains(player.Id))
            {
                DboyPlugin.InfiniteAmmoPlayers.Remove(player.Id);
                response = $"Infinite ammo disabled for {player.Nickname}.";
            }
            else
            {
                DboyPlugin.InfiniteAmmoPlayers.Add(player.Id);
                GiveFullAmmo(player);
                response = $"Infinite ammo enabled for {player.Nickname}.";
            }
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    [CommandHandler(typeof(GameConsoleCommandHandler))]
    public class InfMagCommand : ICommand
    {
        public string Command => "infmag";
        public string[] Aliases => new string[] { };
        public string Description => "Toggles infinite magazines for a player or all players.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1)
            {
                response = "Usage: infmag <player id or name | all>";
                return false;
            }
            
            void GiveFullAmmo(Player p)
            {
                foreach (AmmoType ammoType in Enum.GetValues(typeof(AmmoType)))
                {
                    if(ammoType == AmmoType.None) continue;
                    p.AddAmmo(ammoType, 200);
                }
            }

            string targetArg = arguments.At(0);
            if (targetArg.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                List<Player> allTargets = Player.List.Where(p => !p.IsNPC).ToList();
                allTargets.AddRange(DboyPlugin.ControlledDummies.Values.Select(d => d.DummyPlayer));
                
                bool turnOn = !allTargets.Any(p => DboyPlugin.InfiniteMagPlayers.Contains(p.Id));
                foreach (Player p in allTargets)
                {
                    if (turnOn)
                    {
                        DboyPlugin.InfiniteMagPlayers.Add(p.Id);
                        GiveFullAmmo(p);
                    }
                    else DboyPlugin.InfiniteMagPlayers.Remove(p.Id);
                }
                response = $"Toggled infinite magazines {(turnOn ? "ON" : "OFF")} for all players and dummies.";
                return true;
            }

            Player player = Player.Get(targetArg);
            if (player == null)
            {
                response = $"Player not found: {targetArg}";
                return false;
            }

            if (DboyPlugin.InfiniteMagPlayers.Contains(player.Id))
            {
                DboyPlugin.InfiniteMagPlayers.Remove(player.Id);
                response = $"Infinite magazines disabled for {player.Nickname}.";
            }
            else
            {
                DboyPlugin.InfiniteMagPlayers.Add(player.Id);
                GiveFullAmmo(player);
                response = $"Infinite magazines enabled for {player.Nickname}.";
            }
            return true;
        }
    }

    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    [CommandHandler(typeof(GameConsoleCommandHandler))]
    public class InfStaminaCommand : ICommand
    {
        public string Command => "infstamina";
        public string[] Aliases => new string[] { };
        public string Description => "Toggles infinite stamina for a player or all players.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (arguments.Count < 1)
            {
                response = "Usage: infstamina <player id or name | all>";
                return false;
            }
            
            void TogglePlayerStamina(Player p, bool enable)
            {
                if (enable)
                {
                    if (!DboyPlugin.InfiniteStaminaCoroutines.ContainsKey(p.Id))
                    {
                        DboyPlugin.InfiniteStaminaCoroutines.Add(p.Id, Timing.RunCoroutine(StaminaCoroutine(p)));
                    }
                }
                else
                {
                    if (DboyPlugin.InfiniteStaminaCoroutines.TryGetValue(p.Id, out CoroutineHandle coroutine))
                    {
                        Timing.KillCoroutines(coroutine);
                        DboyPlugin.InfiniteStaminaCoroutines.Remove(p.Id);
                        p.IsUsingStamina = true; 
                    }
                }
            }

            string targetArg = arguments.At(0);
            if (targetArg.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                bool turnOn = DboyPlugin.InfiniteStaminaCoroutines.Count < Player.List.Count(p => !p.IsNPC);
                foreach (Player p in Player.List.Where(x => !x.IsNPC))
                {
                    TogglePlayerStamina(p, turnOn);
                }
                response = $"Toggled infinite stamina {(turnOn ? "ON" : "OFF")} for all players.";
                return true;
            }

            Player player = Player.Get(targetArg);
            if (player == null)
            {
                response = $"Player not found: {targetArg}";
                return false;
            }
            if (player.IsNPC)
            {
                response = "This command cannot be used on NPCs.";
                return false;
            }

            if (DboyPlugin.InfiniteStaminaCoroutines.ContainsKey(player.Id))
            {
                TogglePlayerStamina(player, false);
                response = $"Infinite stamina disabled for {player.Nickname}.";
            }
            else
            {
                TogglePlayerStamina(player, true);
                response = $"Infinite stamina enabled for {player.Nickname}.";
            }
            return true;
        }
        
        private IEnumerator<float> StaminaCoroutine(Player player)
        {
            while (true)
            {
                if (player == null || !player.IsConnected || player.Role.Type == RoleTypeId.Spectator)
                {
                    if(DboyPlugin.InfiniteStaminaCoroutines.ContainsKey(player.Id))
                        DboyPlugin.InfiniteStaminaCoroutines.Remove(player.Id);
                    yield break;
                }

                player.IsUsingStamina = false;
                yield return Timing.WaitForSeconds(0.5f);
            }
        }
    }
    
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    [CommandHandler(typeof(GameConsoleCommandHandler))]
    public class DwStatsCommand : ICommand
    {
        public string Command => "dwstats";
        public string[] Aliases => new string[] {};
        public string Description => "Toggles a UI to see your training stats.";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            List<Player> playersToAffect = new List<Player>();
            string targetArg = arguments.Count > 0 ? arguments.At(0) : (sender as Player)?.UserId ?? "all";
            bool isRefresh = arguments.Any(a => a.Equals("ref", StringComparison.OrdinalIgnoreCase));

            if (targetArg.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                playersToAffect.AddRange(Player.List.Where(p => !p.IsNPC));
            }
            else
            {
                Player targetPlayer = Player.Get(targetArg);
                if (targetPlayer == null)
                {
                    response = "Player not found.";
                    return false;
                }
                playersToAffect.Add(targetPlayer);
            }
            
            foreach (var p in playersToAffect)
            {
                if (!DboyPlugin.PlayerStatistics.ContainsKey(p.Id))
                    DboyPlugin.PlayerStatistics[p.Id] = new PlayerStats();

                if (isRefresh)
                {
                    DboyPlugin.PlayerStatistics[p.Id].Hits = 0;
                    DboyPlugin.PlayerStatistics[p.Id].Shots = 0;
                    continue;
                }
                
                if (DboyPlugin.StatsCoroutines.ContainsKey(p.Id))
                {
                    Timing.KillCoroutines(DboyPlugin.StatsCoroutines[p.Id]);
                    DboyPlugin.StatsCoroutines.Remove(p.Id);
                    p.ShowHint("", 1);
                }
                else
                {
                    DboyPlugin.StatsCoroutines.Add(p.Id, Timing.RunCoroutine(StatsUICoroutine(p)));
                }
            }

            response = isRefresh ? "Statistics have been refreshed." : "Stats UI toggled.";
            return true;
        }

        private IEnumerator<float> StatsUICoroutine(Player player)
        {
            while (true)
            {
                if (player == null || !player.IsConnected)
                {
                    if (DboyPlugin.StatsCoroutines.ContainsKey(player.Id))
                        DboyPlugin.StatsCoroutines.Remove(player.Id);
                    yield break;
                }

                if (DboyPlugin.PlayerStatistics.TryGetValue(player.Id, out PlayerStats stats))
                {
                    string hintText = $"\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n<align=center><color=white>Hits: {stats.Hits}\nShots: {stats.Shots}</color></align>";
                    player.ShowHint(hintText, 1.1f);
                }
                
                yield return Timing.WaitForSeconds(1f);
            }
        }
    }
    
    #endregion

    #region Routines
    public static class MovementRoutines
    {
        private static bool IsDummyValid(Player dummy) => dummy != null && dummy.IsConnected && dummy.IsNPC && DboyPlugin.ControlledDummies.ContainsKey(dummy.Id);
        private const float DummyCenterOffset = 1.0f;
        
        public static IEnumerator<float> MasterMoveCoroutine(DummyState state)
        {
            while (IsDummyValid(state.DummyPlayer) && state.IsActive)
            {
                Timing.KillCoroutines(state.JumpCoroutine);
                bool isJumpPath = state.Path == MovementPath.SideToSideJump || state.Path == MovementPath.ForwardBackJump || state.Path == MovementPath.ZigZag;
                if (isJumpPath)
                    state.JumpCoroutine = Timing.RunCoroutine(JumpHandler(state));
                
                IEnumerator<float> pathCoroutine;
                switch (state.Path)
                {
                    case MovementPath.Juke: pathCoroutine = PathJuke(state); break;
                    case MovementPath.RealisticAim: pathCoroutine = PathRealisticAim(state); break;
                    case MovementPath.SpazAim: pathCoroutine = PathSpazAim(state); break;
                    case MovementPath.ZigZag: pathCoroutine = PathZigZag(state); break;
                    default: pathCoroutine = PathSimple(state); break;
                }
                
                yield return Timing.WaitUntilDone(Timing.RunCoroutine(pathCoroutine));

                if (state.PendingPath.HasValue)
                {
                    state.Path = state.PendingPath.Value;
                    state.PendingPath = null;
                }
            }
        }

        private static IEnumerator<float> PathSimple(DummyState state)
        {
            if (!IsDummyValid(state.DummyPlayer) || !state.IsActive) yield break;

            Vector3 moveVector = (state.Path == MovementPath.ForwardBack || state.Path == MovementPath.ForwardBackJump) ? state.DummyPlayer.Transform.forward : state.DummyPlayer.Transform.right;
            Vector3 targetA = state.StartPosition + moveVector * state.IndividualConfig.MovementDistance;
            Vector3 targetB = state.StartPosition - moveVector * state.IndividualConfig.MovementDistance;

            yield return Timing.WaitUntilDone(Timing.RunCoroutine(MoveToTarget(state, targetA)));
            if (!state.IsActive) yield break;
            yield return Timing.WaitForSeconds(state.IndividualConfig.WaitTime);
            
            yield return Timing.WaitUntilDone(Timing.RunCoroutine(MoveToTarget(state, targetB)));
            if (!state.IsActive) yield break;
            yield return Timing.WaitForSeconds(state.IndividualConfig.WaitTime);
        }
        
        private static IEnumerator<float> PathJuke(DummyState state)
        {
            while (IsDummyValid(state.DummyPlayer) && state.IsActive && !state.PendingPath.HasValue)
            {
                Timing.RunCoroutine(JumpAnimation(state.DummyPlayer, state.IndividualConfig.JumpHeight, state.IndividualConfig.JumpDuration));
                yield return Timing.WaitUntilDone(Timing.RunCoroutine(JukeHorizontalMovement(state, true)));
                if (!IsDummyValid(state.DummyPlayer) || !state.IsActive || state.PendingPath.HasValue) yield break;
                yield return Timing.WaitForSeconds(state.IndividualConfig.WaitTime);

                Timing.RunCoroutine(JumpAnimation(state.DummyPlayer, state.IndividualConfig.JumpHeight, state.IndividualConfig.JumpDuration));
                yield return Timing.WaitUntilDone(Timing.RunCoroutine(JukeHorizontalMovement(state, false)));
                if (!IsDummyValid(state.DummyPlayer) || !state.IsActive || state.PendingPath.HasValue) yield break;
                yield return Timing.WaitForSeconds(state.IndividualConfig.WaitTime);
            }
        }
        
        private static IEnumerator<float> PathSpazAim(DummyState state)
        {
            while (IsDummyValid(state.DummyPlayer) && state.IsActive && !state.PendingPath.HasValue)
            {
                Vector3 randomDirection = new Vector3(Random.Range(-1f, 1f), 0, Random.Range(-1f, 1f)).normalized;
                Vector3 targetDirection = state.DummyPlayer.Position + randomDirection * Random.Range(1f, 3f);
                Quaternion targetRotation = state.DummyPlayer.Rotation * Quaternion.Euler(0, Random.Range(-360f, 360f), 0);
                
                bool isJumping = Random.Range(0, 3) == 0;
                
                float moveTime = 0.5f;
                float timer = 0f;
                Quaternion startRot = state.DummyPlayer.Rotation;
                Vector3 startPos = state.DummyPlayer.Position;
                float baseY = startPos.y; 

                while (timer < moveTime)
                {
                    if (!IsDummyValid(state.DummyPlayer) || !state.IsActive || state.PendingPath.HasValue) yield break;
                    
                    float progress = timer / moveTime;
                    Vector3 currentPos = Vector3.Lerp(startPos, targetDirection, progress);
                    if (!state.IsLookingAtPlayer && !state.IsDueling) 
                        state.DummyPlayer.Rotation = Quaternion.Slerp(startRot, targetRotation, progress);
                    
                    if (isJumping)
                    {
                        float verticalOffset = Mathf.Sin(Mathf.PI * progress) * state.IndividualConfig.JumpHeight;
                        state.DummyPlayer.Position = new Vector3(currentPos.x, baseY + verticalOffset, currentPos.z);
                    }
                    else
                    {
                        if (Physics.Raycast(new Vector3(currentPos.x, currentPos.y + DummyCenterOffset, currentPos.z), Vector3.down, out RaycastHit groundHit, 5.0f, (LayerMask)1))
                            state.DummyPlayer.Position = new Vector3(currentPos.x, groundHit.point.y + DummyCenterOffset, currentPos.z);
                        else
                            state.DummyPlayer.Position = currentPos;
                    }

                    timer += Time.deltaTime;
                    yield return Timing.WaitForOneFrame;
                }
                if (isJumping && IsDummyValid(state.DummyPlayer))
                {
                     state.DummyPlayer.Position = new Vector3(state.DummyPlayer.Position.x, baseY, state.DummyPlayer.Position.z);
                }
            }
        }

        private static IEnumerator<float> PathRealisticAim(DummyState state)
        {
            while (IsDummyValid(state.DummyPlayer) && state.IsActive && !state.PendingPath.HasValue)
            {
                Vector3 moveDirection;
                int dir = Random.Range(0, 4);
                if (dir == 0) moveDirection = state.DummyPlayer.Transform.forward;
                else if (dir == 1) moveDirection = -state.DummyPlayer.Transform.forward;
                else if (dir == 2) moveDirection = state.DummyPlayer.Transform.right;
                else moveDirection = -state.DummyPlayer.Transform.right;

                float moveDist = Random.Range(state.IndividualConfig.MovementDistance * 0.5f, state.IndividualConfig.MovementDistance);
                Vector3 targetPos = state.DummyPlayer.Position + moveDirection * moveDist;
                
                yield return Timing.WaitUntilDone(Timing.RunCoroutine(MoveToTarget(state, targetPos)));
                
                if (!IsDummyValid(state.DummyPlayer) || !state.IsActive || state.PendingPath.HasValue) yield break;
                
                if (!state.IsLookingAtPlayer && !state.IsDueling)
                {
                    float lookTime = Random.Range(1.0f, 2.5f);
                    float timer = 0f;
                    Quaternion startRot = state.DummyPlayer.Rotation;
                    Quaternion targetRot = startRot * Quaternion.Euler(0, Random.Range(-45f, 45f), 0);

                    while (timer < lookTime)
                    {
                        if (!IsDummyValid(state.DummyPlayer) || !state.IsActive || state.PendingPath.HasValue) yield break;
                        state.DummyPlayer.Rotation = Quaternion.Slerp(startRot, targetRot, timer / lookTime);
                        timer += Time.deltaTime;
                        yield return Timing.WaitForOneFrame;
                    }
                }
                
                yield return Timing.WaitForSeconds(state.IndividualConfig.WaitTime);
            }
        }

        private static IEnumerator<float> PathZigZag(DummyState state)
        {
            bool moveRight = true;
            while (IsDummyValid(state.DummyPlayer) && state.IsActive && !state.PendingPath.HasValue)
            {
                Vector3 horizontalDir = moveRight ? state.DummyPlayer.Transform.right : -state.DummyPlayer.Transform.right;
                Vector3 verticalDir = state.DummyPlayer.Transform.forward * Random.Range(-0.5f, 0.5f);
                Vector3 combinedDir = (horizontalDir + verticalDir).normalized;

                float moveDist = Random.Range(state.IndividualConfig.MovementDistance * 0.7f, state.IndividualConfig.MovementDistance * 1.3f);
                Vector3 targetPos = state.DummyPlayer.Position + combinedDir * moveDist;
                
                if (Random.Range(0,3) == 0)
                    Timing.RunCoroutine(JumpAnimation(state.DummyPlayer, state.IndividualConfig.JumpHeight, state.IndividualConfig.JumpDuration));

                yield return Timing.WaitUntilDone(Timing.RunCoroutine(MoveToTarget(state, targetPos)));
                if (!IsDummyValid(state.DummyPlayer) || !state.IsActive || state.PendingPath.HasValue) yield break;

                moveRight = !moveRight;
                yield return Timing.WaitForSeconds(state.IndividualConfig.WaitTime);
            }
        }

        private static IEnumerator<float> MoveToTarget(DummyState state, Vector3 target)
        {
            float stuckTimer = 0f;
            Vector3 lastPosition = state.DummyPlayer.Position;

            while (IsDummyValid(state.DummyPlayer) && state.IsActive && Vector3.Distance(new Vector2(state.DummyPlayer.Position.x, state.DummyPlayer.Position.z), new Vector2(target.x, target.z)) > 0.15f)
            {
                DummyAI.MoveToTargetFrame(state, target);
                
                if (Vector3.Distance(lastPosition, state.DummyPlayer.Position) < 0.01f)
                    stuckTimer += Time.deltaTime;
                else
                    stuckTimer = 0f;

                if (stuckTimer > 0.25f)
                {
                    if (DboyPlugin.Singleton.Config.Debug)
                        Log.Debug($"Dummy {state.DummyPlayer.Id} is stuck, breaking movement.");
                    yield break;
                }
                
                lastPosition = state.DummyPlayer.Position;
                yield return Timing.WaitForOneFrame;
            }
        }

        private static IEnumerator<float> JukeHorizontalMovement(DummyState state, bool isLeftJuke)
        {
            float halfDuration = state.IndividualConfig.JumpDuration / 2f;
            Transform dummyTransform = state.DummyPlayer.Transform;
            
            Vector3 forwardLeft = (dummyTransform.forward - dummyTransform.right).normalized;
            Vector3 forwardRight = (dummyTransform.forward + dummyTransform.right).normalized;

            Vector3 initialDirection = isLeftJuke ? forwardLeft : forwardRight;
            Vector3 returnDirection = -initialDirection;

            float timer = 0f;
            while (timer < halfDuration)
            {
                if (!IsDummyValid(state.DummyPlayer)) yield break;
                state.DummyPlayer.Position += initialDirection * state.CurrentSpeed * Time.deltaTime;
                timer += Time.deltaTime;
                yield return Timing.WaitForOneFrame;
            }

            timer = 0f;
            while (timer < halfDuration)
            {
                if (!IsDummyValid(state.DummyPlayer)) yield break;
                state.DummyPlayer.Position += returnDirection * state.CurrentSpeed * Time.deltaTime;
                timer += Time.deltaTime;
                yield return Timing.WaitForOneFrame;
            }
        }
        
        private static IEnumerator<float> JumpHandler(DummyState state)
        {
            while (IsDummyValid(state.DummyPlayer) && state.IsActive)
            {
                float waitTime;
                if (state.IndividualConfig.JumpFrequency > 0 && state.IndividualConfig.JumpFrequencyTimeframe > 0)
                {
                    waitTime = state.IndividualConfig.JumpFrequencyTimeframe / state.IndividualConfig.JumpFrequency;
                }
                else
                {
                    waitTime = Random.Range(1.5f, 3.0f);
                }

                yield return Timing.WaitForSeconds(waitTime);
                if (!IsDummyValid(state.DummyPlayer) || !state.IsActive) break;

                if (state.IndividualConfig.JumpHeight > 0)
                {
                    Timing.RunCoroutine(JumpAnimation(state.DummyPlayer, state.IndividualConfig.JumpHeight, state.IndividualConfig.JumpDuration));
                }
            }
        }
        
        public static IEnumerator<float> JumpAnimation(Player dummy, float height, float duration)
        {
            if (!IsDummyValid(dummy)) yield break;

            float timer = 0f;
            float baseY = dummy.Position.y;

            while (timer < duration)
            {
                if (!IsDummyValid(dummy)) yield break;
                
                float verticalOffset = Mathf.Sin(Mathf.PI * (timer / duration)) * height;
                dummy.Position = new Vector3(dummy.Position.x, baseY + verticalOffset, dummy.Position.z);

                timer += Time.deltaTime;
                yield return Timing.WaitForOneFrame;
            }
            
            if (IsDummyValid(dummy))
            {
                dummy.Position = new Vector3(dummy.Position.x, baseY, dummy.Position.z);
            }
        }

        public static IEnumerator<float> ImpulseCoroutine(DummyState state)
        {
            int currentIndex = 0;
            if (state.IndividualConfig.ImpulseSpeedKeys.Count == 0)
            {
                Log.Warn($"Dummy {state.DummyPlayer.Id} has no impulse speed keys defined. Stopping coroutine.");
                yield break;
            }
            
            state.CurrentSpeed = state.IndividualConfig.ImpulseSpeedKeys[0];

            while (state.IsActive && state.IsImpulsive && IsDummyValid(state.DummyPlayer))
            {
                float waitTime;
                switch (state.IndividualConfig.ImpulseFrequency)
                {
                    case 1: waitTime = Random.Range(2.0f, 3.0f); break; 
                    case 3: waitTime = Random.Range(0.3f, 0.8f); break; 
                    default: waitTime = Random.Range(1.0f, 2.0f); break;
                }
                
                float startSpeed = state.CurrentSpeed;
                currentIndex = (currentIndex + 1) % state.IndividualConfig.ImpulseSpeedKeys.Count;
                float targetSpeed = state.IndividualConfig.ImpulseSpeedKeys[currentIndex];

                if (state.IndividualConfig.ImpulseUseGradient)
                {
                    float timer = 0f;
                    while (timer < waitTime)
                    {
                        if (!state.IsActive || !state.IsImpulsive) yield break;
                        state.CurrentSpeed = Mathf.Lerp(startSpeed, targetSpeed, timer / waitTime);
                        timer += Time.deltaTime;
                        yield return Timing.WaitForOneFrame;
                    }
                }
                else
                {
                    yield return Timing.WaitForSeconds(waitTime);
                }
                
                if (state.IsActive && state.IsImpulsive)
                    state.CurrentSpeed = targetSpeed;
            }
        }
        
        public static IEnumerator<float> RecoilCoroutine(Player dummy)
        {
            while (IsDummyValid(dummy))
            {
                if (DboyPlugin.ControlledDummies.TryGetValue(dummy.Id, out var state) && (state.IsLookingAtPlayer || state.IsDueling))
                {
                    yield return Timing.WaitForSeconds(1f);
                    continue;
                }

                yield return Timing.WaitForSeconds(Random.Range(1.0f, 2.5f));
                if (!IsDummyValid(dummy)) yield break;
                Quaternion originalRotation = dummy.Rotation;
                float kickVertical = Random.Range(2.0f, 3.0f), kickHorizontal = Random.Range(-0.4f, 0.4f);
                Quaternion recoilRotation = originalRotation * Quaternion.Euler(-kickVertical, kickHorizontal, 0);

                const float kickDuration = 0.08f;
                float elapsedTime = 0f;
                while (elapsedTime < kickDuration)
                {
                    if (!IsDummyValid(dummy)) yield break;
                    dummy.Rotation = Quaternion.Slerp(originalRotation, recoilRotation, elapsedTime / kickDuration);
                    elapsedTime += Time.deltaTime;
                    yield return Timing.WaitForOneFrame;
                }

                float recoverDuration = Random.Range(0.2f, 0.4f);
                elapsedTime = 0f;
                Quaternion kickedRotation = dummy.Rotation;
                while (elapsedTime < recoverDuration)
                {
                    if (!IsDummyValid(dummy)) yield break;
                    dummy.Rotation = Quaternion.Slerp(kickedRotation, originalRotation, elapsedTime / recoverDuration);
                    elapsedTime += Time.deltaTime;
                    yield return Timing.WaitForOneFrame;
                }
                if (IsDummyValid(dummy)) dummy.Rotation = originalRotation;
                yield return Timing.WaitForSeconds(0.5f);
                if (!IsDummyValid(dummy)) yield break;
                
                Quaternion aimStartRotation = dummy.Rotation;
                Quaternion aimTargetRotation = aimStartRotation * Quaternion.Euler(Random.Range(-0.5f, 0.5f), Random.Range(-1.0f, 1.0f), 0);
                float aimDuration = Random.Range(1.0f, 1.5f);
                elapsedTime = 0f;
                while (elapsedTime < aimDuration)
                {
                    if (!IsDummyValid(dummy)) yield break;
                    dummy.Rotation = Quaternion.Slerp(aimStartRotation, aimTargetRotation, elapsedTime / aimDuration);
                    elapsedTime += Time.deltaTime;
                    yield return Timing.WaitForOneFrame;
                }
            }
        }

        public static IEnumerator<float> LookAtPlayerCoroutine(DummyState state)
        {
            while (IsDummyValid(state.DummyPlayer) && state.IsLookingAtPlayer)
            {
                Player target = Player.List
                    .Where(p => !p.IsNPC && p.IsAlive && p.Id != state.DummyPlayer.Id)
                    .OrderBy(p => Vector3.Distance(p.Position, state.DummyPlayer.Position))
                    .FirstOrDefault();

                if (target != null)
                {
                    Vector3 direction = target.Position - state.DummyPlayer.Position;
                    direction.y = 0;
                    direction.Normalize();

                    if (direction != Vector3.zero)
                    {
                        Quaternion lookRotation = Quaternion.LookRotation(direction);
                        state.DummyPlayer.Rotation = Quaternion.Slerp(state.DummyPlayer.Rotation, lookRotation, Time.deltaTime * 15f);
                    }
                }
                
                yield return Timing.WaitForOneFrame;
            }
        }
    }
    #endregion
}