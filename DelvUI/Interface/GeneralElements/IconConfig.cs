using Dalamud.Game.ClientState.Objects.Types;
using DelvUI.Config;
using DelvUI.Config.Attributes;
using DelvUI.Enums;
using DelvUI.Helpers;
using DelvUI.Interface.Party;
using Lumina.Excel.Sheets;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace DelvUI.Interface.GeneralElements
{
    public class IconConfig : AnchorablePluginConfigObject
    {
        [Anchor("Frame Anchor")]
        [Order(16)]
        public DrawAnchor FrameAnchor = DrawAnchor.Center;

        // don't remove (used by json converter)
        public IconConfig()
        {
            Strata = StrataLevel.MID_HIGH;
        }

        public IconConfig(Vector2 position, Vector2 size, DrawAnchor anchor, DrawAnchor frameAnchor)
        {
            Position = position;
            Size = size;
            Anchor = anchor;
            FrameAnchor = frameAnchor;

            Strata = StrataLevel.MID_HIGH;
        }
    }

    public class IconWithLabelConfig : IconConfig
    {
        [NestedConfig("Label", 20)]
        public NumericLabelConfig NumericLabel = new NumericLabelConfig(Vector2.Zero, "", DrawAnchor.Center, DrawAnchor.Center);

        public IconWithLabelConfig(Vector2 position, Vector2 size, DrawAnchor anchor, DrawAnchor frameAnchor)
            : base(position, size, anchor, frameAnchor)
        {
        }
    }

    public class RoleJobIconConfig : IconConfig
    {
        public RoleJobIconConfig() : base() { }

        public RoleJobIconConfig(Vector2 position, Vector2 size, DrawAnchor anchor, DrawAnchor frameAnchor)
            : base(position, size, anchor, frameAnchor)
        {
        }

        [Combo("Style", "Style 1", "Style 2", "Style 3", spacing = true)]
        [Order(25)]
        public int Style = 0;

        [Checkbox("Use Role Icons", spacing = true)]
        [Order(30)]
        public bool UseRoleIcons = false;

        [Checkbox("Use Specific DPS Role Icons")]
        [Order(35, collapseWith = nameof(UseRoleIcons))]
        public bool UseSpecificDPSRoleIcons = false;
    }

    public class SignIconConfig : IconConfig
    {
        public SignIconConfig() : base() { }

        public SignIconConfig(Vector2 position, Vector2 size, DrawAnchor anchor, DrawAnchor frameAnchor)
            : base(position, size, anchor, frameAnchor)
        {
        }

        [Checkbox("Preview")]
        [Order(35)]
        public bool Preview = false;

        public uint? IconID(IGameObject? actor)
        {
            if (Preview)
            {
                return 61231;
            }

            return Utils.SignIconIDForActor(actor);
        }
    }

    public class NameplateIconConfig : IconConfig
    {
        public NameplateIconConfig() : base() { }

        public NameplateIconConfig(Vector2 position, Vector2 size, DrawAnchor anchor, DrawAnchor frameAnchor)
            : base(position, size, anchor, frameAnchor)
        {
        }

        [Combo("Nameplate Label Anchor", new string[] { "Name", "Title", "Highest", "Lowest" }, spacing = true)]
        [Order(17)]
        public NameplateLabelAnchor NameplateLabelAnchor = NameplateLabelAnchor.Name;

        [Checkbox("Prioritize Health Bar as Anchor when visible", help = "When enabled, the icon will anchor to the Health Bar if it's visible.\nIf the Health Bar disappears, it will anchor back to the desired label.")]
        [Order(18)]
        public bool PrioritizeHealthBarAnchor = false;
    }

    public class NameplatePlayerIconConfig : NameplateIconConfig
    {
        public const uint StatusBusy = 12;
        public const uint StatusPlayingTripleTriad = 14;
        public const uint StatusViewingCutscene = 15;
        public const uint StatusUsingChocoboPorter = 16;
        public const uint StatusAway = 17;
        public const uint StatusCameraMode = 18;
        public const uint StatusLookingForRepairs = 19;
        public const uint StatusLookingToRepair = 20;
        public const uint StatusLookingToMeld = 21;
        public const uint StatusRolePlaying = 22;
        public const uint StatusLookingForParty = 23;
        public const uint StatusWaitingForDutyFinder = 25;
        public const uint StatusRecruitingPartyMembers = 26;

        private static readonly uint[] TrackedStatusIds =
        {
            StatusBusy,
            StatusPlayingTripleTriad,
            StatusViewingCutscene,
            StatusUsingChocoboPorter,
            StatusAway,
            StatusCameraMode,
            StatusLookingForRepairs,
            StatusLookingToRepair,
            StatusLookingToMeld,
            StatusRolePlaying,
            StatusLookingForParty,
            StatusWaitingForDutyFinder,
            StatusRecruitingPartyMembers
        };

        private static readonly Dictionary<uint, uint> StatusIconCache = new();

        public NameplatePlayerIconConfig() : base() { }

        public NameplatePlayerIconConfig(Vector2 position, Vector2 size, DrawAnchor anchor, DrawAnchor frameAnchor)
            : base(position, size, anchor, frameAnchor)
        {
        }

        [Checkbox("Only show disconnected icon", spacing = true)]
        [Order(19)]
        public bool OnlyShowDisconnected = false;

        [Checkbox("Show Away/Busy", spacing = true)]
        [Order(20)]
        public bool ShowAwayBusy = true;

        [Checkbox("Show Role-playing")]
        [Order(21)]
        public bool ShowRolePlaying = true;

        [Checkbox("Show Party Status", help = "Looking for Party, Recruiting Party Members, and Waiting for Duty Finder.")]
        [Order(22)]
        public bool ShowPartyStatus = true;

        [Checkbox("Show Crafting Status", help = "Looking to Meld Materia, Looking to Repair, and Looking for Repairs.")]
        [Order(23)]
        public bool ShowCraftingStatus = true;

        [Checkbox("Show Activity Status", help = "Camera Mode (Group Pose), Viewing Cutscene, Playing Triple Triad, and Using a Chocobo Porter.")]
        [Order(24)]
        public bool ShowActivityStatus = true;

        public bool ShouldDrawIcon(int iconId)
        {
            if (!OnlyShowDisconnected) { return true; }

            return IsDisconnectedIcon(iconId);
        }

        public uint? GetIconId(ICharacter character, int namePlateIconId)
        {
            if (OnlyShowDisconnected)
            {
                return IsDisconnectedIcon(namePlateIconId) ? (uint)namePlateIconId : null;
            }

            uint statusId = character.OnlineStatus.RowId;
            if (IsStatusEnabled(statusId))
            {
                uint statusIcon = IconForStatus(statusId);
                if (statusIcon > 0)
                {
                    return statusIcon;
                }
            }

            if (namePlateIconId > 0 && !IsDisabledTrackedIcon(namePlateIconId))
            {
                return (uint)namePlateIconId;
            }

            return null;
        }

        public bool IsStatusEnabled(uint statusId)
        {
            return statusId switch
            {
                StatusAway or StatusBusy => ShowAwayBusy,
                StatusRolePlaying => ShowRolePlaying,
                StatusLookingForParty or StatusRecruitingPartyMembers or StatusWaitingForDutyFinder => ShowPartyStatus,
                StatusLookingToMeld or StatusLookingToRepair or StatusLookingForRepairs => ShowCraftingStatus,
                StatusCameraMode or StatusViewingCutscene or StatusPlayingTripleTriad or StatusUsingChocoboPorter => ShowActivityStatus,
                _ => false
            };
        }

        private bool IsDisabledTrackedIcon(int iconId)
        {
            foreach (uint statusId in TrackedStatusIds)
            {
                if (MatchesStatusIcon(iconId, statusId) && !IsStatusEnabled(statusId))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsDisconnectedIcon(int iconId)
        {
            return (iconId >= 61503 && iconId <= 61505) ||
                   (iconId >= 61553 && iconId <= 61555);
        }

        private static bool MatchesStatusIcon(int iconId, uint statusId)
        {
            uint icon = IconForStatus(statusId);
            return icon > 0 && (iconId == icon || iconId == icon + 50);
        }

        private static uint IconForStatus(uint statusId)
        {
            if (StatusIconCache.TryGetValue(statusId, out uint cachedIcon))
            {
                return cachedIcon;
            }

            uint icon = 0;
            if (Plugin.DataManager.GetExcelSheet<OnlineStatus>().TryGetRow(statusId, out OnlineStatus row))
            {
                icon = row.Icon;
            }

            StatusIconCache[statusId] = icon;
            return icon;
        }
    }

    public class NameplateRoleJobIconConfig : RoleJobIconConfig
    {
        public NameplateRoleJobIconConfig() : base() { }

        public NameplateRoleJobIconConfig(Vector2 position, Vector2 size, DrawAnchor anchor, DrawAnchor frameAnchor)
            : base(position, size, anchor, frameAnchor)
        {
        }

        [Combo("Nameplate Label Anchor", new string[] { "Name", "Title", "Highest", "Lowest" }, spacing = true)]
        [Order(17)]
        public NameplateLabelAnchor NameplateLabelAnchor = NameplateLabelAnchor.Name;

        [Checkbox("Prioritize Health Bar as Anchor when visible", help = "When enabled, the icon will anchor to the Health Bar if it's visible.\nIf the Health Bar disappears, it will anchor back to the desired label.")]
        [Order(18)]
        public bool PrioritizeHealthBarAnchor = false;
    }

    public class PartyFramesIconsConverter : PluginConfigObjectConverter
    {
        public PartyFramesIconsConverter()
        {
            SameTypeFieldConverter<DrawAnchor> converter = new SameTypeFieldConverter<DrawAnchor>("FrameAnchor", DrawAnchor.Center);
            FieldConvertersMap.Add("HealthBarAnchor", converter);
        }

        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(PartyFramesRoleIconConfig) ||
                   objectType == typeof(PartyFramesLeaderIconConfig);
        }
    }

    public enum NameplateLabelAnchor
    {
        Name = 0,
        Title = 1,
        Highest = 2,
        Lowest = 3
    }
}
