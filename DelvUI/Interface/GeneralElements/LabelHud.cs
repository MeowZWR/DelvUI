using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface;
using DelvUI.Config;
using DelvUI.Helpers;
using Dalamud.Bindings.ImGui;
using Lumina.Excel.Sheets;
using System;
using System.Numerics;

namespace DelvUI.Interface.GeneralElements
{
    public class LabelHud : HudElement
    {
        private LabelConfig Config => (LabelConfig)_config;

        public LabelHud(LabelConfig config) : base(config)
        {
        }

        protected override void CreateDrawActions(Vector2 origin)
        {
            // unused
        }

        public override void Draw(Vector2 origin)
        {
            Draw(origin);
        }

        public virtual void Draw(
            Vector2 origin,
            Vector2? parentSize = null,
            IGameObject? actor = null,
            string? actorName = null,
            uint? actorCurrentHp = null,
            uint? actorMaxHp = null,
            bool? isPlayerName = null,
            string? title = null)
        {
            if (!Config.Enabled || Config.GetText() == null)
            {
                return;
            }

            string? text = actor == null && actorName == null && actorCurrentHp == null && actorMaxHp == null && title == null ?
                Config.GetText() :
                TextTagsHelper.FormattedText(Config.GetText(), actor, actorName, actorCurrentHp, actorMaxHp, isPlayerName, title);

            DrawLabel(text, origin, parentSize ?? Vector2.Zero, actor);
        }

        protected virtual void DrawLabel(string text, Vector2 parentPos, Vector2 parentSize, IGameObject? actor = null)
        {
            Vector2 size;
            Vector2 pos;

            if (Config.UseSystemFont())
            {
                ImGui.PushFont(UiBuilder.DefaultFont);
                size = ImGui.CalcTextSize(text) * Config.GetFontScale();
                pos = Utils.GetAnchoredPosition(Utils.GetAnchoredPosition(parentPos + Config.Position, -parentSize, Config.FrameAnchor), size, Config.TextAnchor);
                ImGui.PopFont();
            }
            else
            {
                using (FontsManager.Instance.PushFont(Config.FontID))
                {
                    size = ImGui.CalcTextSize(text) * Config.GetFontScale();
                    pos = Utils.GetAnchoredPosition(Utils.GetAnchoredPosition(parentPos + Config.Position, -parentSize, Config.FrameAnchor), size, Config.TextAnchor);
                }
            }

            DrawLabel(text, pos, size, Color(actor));
        }

        public Vector2 MeasureText(string text)
        {
            if (Config.UseSystemFont())
            {
                ImGui.PushFont(UiBuilder.DefaultFont);
                Vector2 size = ImGui.CalcTextSize(text) * Config.GetFontScale();
                ImGui.PopFont();
                return size;
            }
            else
            {
                using (FontsManager.Instance.PushFont(Config.FontID))
                {
                    return ImGui.CalcTextSize(text) * Config.GetFontScale();
                }
            }
        }

        public void DrawLabel(string text, Vector2 pos, Vector2 size, PluginConfigColor color, float? alpha = null, bool ignoreEnabled = false)
        {
            if (!ignoreEnabled && !Config.Enabled) { return; }

            PluginConfigColor fillColor = color;
            PluginConfigColor shadowColor = Config.ShadowConfig.Color;
            PluginConfigColor outlineColor = Config.GetOutlineColor();

            if (alpha.HasValue)
            {
                fillColor = fillColor.WithAlpha(alpha.Value);
                shadowColor = shadowColor.WithAlpha(alpha.Value);
                outlineColor = outlineColor.WithAlpha(alpha.Value);
            }

            Action<ImDrawListPtr> action = (ImDrawListPtr drawList) =>
            {
                if (Config.ShadowConfig.Enabled)
                {
                    DrawHelper.DrawShadowText(text, pos, fillColor.Base, shadowColor.Base, drawList, Config.ShadowConfig.Offset, Config.ShadowConfig.Thickness);
                }

                if (Config.ShowOutline)
                {
                    DrawHelper.DrawOutlinedText(text, pos, fillColor.Base, outlineColor.Base, drawList);
                }

                if (!Config.ShowOutline && !Config.ShadowConfig.Enabled)
                {
                    drawList.AddText(pos, fillColor.Base, text);
                }
            };

            DrawHelper.DrawInWindow(ID, pos, size, false, (drawList) =>
            {
                if (Config.UseSystemFont())
                {
                    ImGui.SetWindowFontScale(Config.GetFontScale());
                    ImGui.PushFont(UiBuilder.DefaultFont);
                    action(drawList);
                    ImGui.PopFont();
                    ImGui.SetWindowFontScale(1);
                }
                else
                {
                    using (FontsManager.Instance.PushFont(Config.FontID))
                    {
                        action(drawList);
                    }
                }
            });
        }

        public void DrawColoredLabel(
            string fullText,
            string? coloredTarget,
            Interface.Nameplates.ColoredTextSegment[]? segments,
            Vector2 pos,
            Vector2 size,
            PluginConfigColor color,
            float? alpha = null,
            bool ignoreEnabled = false)
        {
            if (segments == null || segments.Length == 0)
            {
                DrawLabel(fullText, pos, size, color, alpha, ignoreEnabled);
                return;
            }

            if (!ignoreEnabled && !Config.Enabled) { return; }

            string prefix = "";
            string suffix = "";
            if (!string.IsNullOrEmpty(coloredTarget))
            {
                int idx = fullText.IndexOf(coloredTarget, StringComparison.Ordinal);
                if (idx < 0)
                {
                    DrawLabel(fullText, pos, size, color, alpha, ignoreEnabled);
                    return;
                }

                if (idx > 0)
                {
                    prefix = fullText.Substring(0, idx);
                }
                int afterIdx = idx + coloredTarget.Length;
                if (afterIdx < fullText.Length)
                {
                    suffix = fullText.Substring(afterIdx);
                }
            }

            PluginConfigColor defaultFill = color;
            PluginConfigColor shadowColor = Config.ShadowConfig.Color;
            PluginConfigColor defaultOutline = Config.GetOutlineColor();

            if (alpha.HasValue)
            {
                defaultFill = defaultFill.WithAlpha(alpha.Value);
                shadowColor = shadowColor.WithAlpha(alpha.Value);
                defaultOutline = defaultOutline.WithAlpha(alpha.Value);
            }

            float alphaScale = alpha ?? color.Vector.W;
            float fontScale = Config.GetFontScale();

            Action<ImDrawListPtr> action = (ImDrawListPtr drawList) =>
            {
                float cursorX = pos.X;

                void DrawPart(string partText, uint fillAbgr, uint outlineAbgr)
                {
                    if (string.IsNullOrEmpty(partText)) { return; }

                    Vector2 partPos = new Vector2(cursorX, pos.Y);
                    if (Config.ShadowConfig.Enabled)
                    {
                        DrawHelper.DrawShadowText(partText, partPos, fillAbgr, shadowColor.Base, drawList, Config.ShadowConfig.Offset, Config.ShadowConfig.Thickness);
                    }

                    if (Config.ShowOutline)
                    {
                        DrawHelper.DrawOutlinedText(partText, partPos, fillAbgr, outlineAbgr, drawList);
                    }

                    if (!Config.ShowOutline && !Config.ShadowConfig.Enabled)
                    {
                        drawList.AddText(partPos, fillAbgr, partText);
                    }

                    cursorX += ImGui.CalcTextSize(partText).X * fontScale;
                }

                if (prefix.Length > 0)
                {
                    DrawPart(prefix, defaultFill.Base, defaultOutline.Base);
                }

                foreach (var seg in segments)
                {
                    uint segFill = seg.ForegroundAbgr.HasValue
                        ? ApplyAlphaToAbgr(seg.ForegroundAbgr.Value, alphaScale)
                        : defaultFill.Base;
                    uint segOutline = seg.GlowAbgr.HasValue
                        ? ApplyAlphaToAbgr(seg.GlowAbgr.Value, alphaScale)
                        : defaultOutline.Base;

                    DrawPart(seg.Text, segFill, segOutline);
                }

                if (suffix.Length > 0)
                {
                    DrawPart(suffix, defaultFill.Base, defaultOutline.Base);
                }
            };

            DrawHelper.DrawInWindow(ID, pos, size, false, (drawList) =>
            {
                if (Config.UseSystemFont())
                {
                    ImGui.SetWindowFontScale(fontScale);
                    ImGui.PushFont(UiBuilder.DefaultFont);
                    action(drawList);
                    ImGui.PopFont();
                    ImGui.SetWindowFontScale(1);
                }
                else
                {
                    using (FontsManager.Instance.PushFont(Config.FontID))
                    {
                        action(drawList);
                    }
                }
            });
        }

        private static uint ApplyAlphaToAbgr(uint abgr, float alpha)
        {
            uint baseAlpha = (abgr >> 24) & 0xFF;
            uint scaledAlpha = (uint)Math.Clamp((int)MathF.Round(baseAlpha * alpha), 0, 255);
            return (abgr & 0x00FFFFFF) | (scaledAlpha << 24);
        }

        public virtual PluginConfigColor Color(IGameObject? actor = null)
        {
            switch (Config.UseJobColor)
            {
                case true when (actor is ICharacter || actor is IBattleNpc battleNpc && battleNpc.ClassJob.RowId > 0):
                    return ColorUtils.ColorForActor(actor);
                case true when actor is not ICharacter:
                    return GlobalColors.Instance.NPCFriendlyColor;
            }

            switch (Config.UseRoleColor)
            {
                case true when (actor is ICharacter || actor is IBattleNpc battleNpc && battleNpc.ClassJob.RowId > 0):
                    {
                        ICharacter? character = actor as ICharacter;
                        return character != null && character.ClassJob.RowId > 0 ?
                            GlobalColors.Instance.SafeRoleColorForJobId(character.ClassJob.RowId) :
                            ColorUtils.ColorForActor(character);
                    }
                case true when actor is not ICharacter:
                    return GlobalColors.Instance.NPCFriendlyColor;
                default:
                    return Config.GetColor();
            }
        }

        public virtual (string, Vector2, Vector2, PluginConfigColor) PreCalculate(
            Vector2 origin,
            Vector2? parentSize = null,
            IGameObject? actor = null,
            string? actorName = null,
            uint? actorCurrentHp = null,
            uint? actorMaxHp = null,
            bool? isPlayerName = null,
            string? title = null)
        {
            if (!Config.Enabled || Config.GetText() == null)
            {
                return ("", Vector2.Zero, Vector2.Zero, Color(null));
            }

            string? text = actor == null && actorName == null && actorCurrentHp == null && actorMaxHp == null && title == null ?
                Config.GetText() :
                TextTagsHelper.FormattedText(Config.GetText(), actor, actorName, actorCurrentHp, actorMaxHp, isPlayerName, title);

            Vector2 pSize = parentSize ?? Vector2.Zero;
            Vector2 size;
            Vector2 pos;

            if (Config.UseSystemFont())
            {
                ImGui.PushFont(UiBuilder.DefaultFont);
                size = ImGui.CalcTextSize(text) * Config.GetFontScale();
                pos = Utils.GetAnchoredPosition(Utils.GetAnchoredPosition(origin + Config.Position, -pSize, Config.FrameAnchor), size, Config.TextAnchor);
                ImGui.PopFont();
            }
            else
            {
                using (FontsManager.Instance.PushFont(Config.FontID))
                {
                    size = ImGui.CalcTextSize(text) * Config.GetFontScale();
                    pos = Utils.GetAnchoredPosition(Utils.GetAnchoredPosition(origin + Config.Position, -pSize, Config.FrameAnchor), size, Config.TextAnchor);
                }
            }

            return (text, pos, size, Color(actor));
        }
    }

    public class IconLabelHud : LabelHud
    {
        private IconLabelConfig Config => (IconLabelConfig)_config;

        public IconLabelHud(IconLabelConfig config) : base(config)
        {
        }

        public override void Draw(Vector2 origin,
            Vector2? parentSize = null,
            IGameObject? actor = null,
            string? actorName = null,
            uint? actorCurrentHp = null,
            uint? actorMaxHp = null,
            bool? isPlayerName = null,
            string? title = null)
        {
            string? text = Config.GetText();
            if (!Config.Enabled || text == null)
            {
                return;
            }

            DrawLabel(text, origin, parentSize ?? Vector2.Zero, actor);
        }

        protected override void DrawLabel(string text, Vector2 parentPos, Vector2 parentSize, IGameObject? actor = null)
        {
            ImGui.PushFont(UiBuilder.IconFont);
            Vector2 size = ImGui.CalcTextSize(text) * Config.GetFontScale();
            Vector2 pos = Utils.GetAnchoredPosition(Utils.GetAnchoredPosition(parentPos + Config.Position, -parentSize, Config.FrameAnchor), size, Config.TextAnchor);
            ImGui.PopFont();

            DrawHelper.DrawInWindow(ID, pos, size, false, (drawList) =>
            {
                ImGui.SetWindowFontScale(Config.GetFontScale());
                ImGui.PushFont(UiBuilder.IconFont);

                PluginConfigColor? color = Color(actor);

                if (Config.ShadowConfig.Enabled)
                {
                    DrawHelper.DrawShadowText(text, pos, color.Base, Config.ShadowConfig.Color.Base, drawList, Config.ShadowConfig.Offset, Config.ShadowConfig.Thickness);
                }

                if (Config.ShowOutline)
                {
                    DrawHelper.DrawOutlinedText(text, pos, color.Base, Config.OutlineColor.Base, drawList);
                }

                if (!Config.ShowOutline && !Config.ShadowConfig.Enabled)
                {
                    drawList.AddText(pos, color.Base, text);
                }

                ImGui.PopFont();
                ImGui.SetWindowFontScale(1);
            });
        }
    }
}