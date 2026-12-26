using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Memory;
using DelvUI.Config;
using DelvUI.Helpers;
using DelvUI.Interface.GeneralElements;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Dalamud.Bindings.ImGui;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using static FFXIVClientStructs.FFXIV.Client.UI.AddonNamePlate;
using static FFXIVClientStructs.FFXIV.Client.UI.RaptureAtkModule;
using static FFXIVClientStructs.FFXIV.Client.UI.UI3DModule;
using StructsFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;
using StructsGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace DelvUI.Interface.Nameplates
{
    internal class NameplatesManager : IDisposable
    {
        #region Singleton
        public static NameplatesManager Instance { get; private set; } = null!;
        private NameplatesGeneralConfig _config = null!;

        private NameplatesManager()
        {
            Plugin.ClientState.TerritoryChanged -= ClientStateOnTerritoryChangedEvent;
            ConfigurationManager.Instance.ResetEvent += OnConfigReset;

            OnConfigReset(ConfigurationManager.Instance);
        }

        public static void Initialize()
        {
            Instance = new NameplatesManager();
        }

        ~NameplatesManager()
        {
            Dispose(false);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected void Dispose(bool disposing)
        {
            if (!disposing)
            {
                return;
            }

            Plugin.ClientState.TerritoryChanged -= ClientStateOnTerritoryChangedEvent;

            Instance = null!;
        }

        private void OnConfigReset(ConfigurationManager sender)
        {
            _config = sender.GetConfigObject<NameplatesGeneralConfig>();
        }
        #endregion Singleton

        private const int NameplateCount = 50;
        private const int NameplateDataArrayIndex = 4; // TODO: Rework to use NamePlateStringArray if it exists or use AtkStage.Instance()->GetStringArrayData(StringArrayType.NamePlate)
        private Vector2 _averageNameplateSize = new Vector2(250, 150);
        private List<NameplateData> _data = new List<NameplateData>();
        public IReadOnlyCollection<NameplateData> Data => _data.AsReadOnly();

        private NameplatesCache _cache = new NameplatesCache(50);
        private readonly RenderedNameplateCacheEntry[] _renderedTextCache = new RenderedNameplateCacheEntry[NameplateCount];

        private void ClientStateOnTerritoryChangedEvent(uint territoryId)
        {
            _cache.Clear();
            Array.Clear(_renderedTextCache, 0, _renderedTextCache.Length);
        }

        public unsafe void Update()
        {
            if (!_config.Enabled) { return; }

            UIModule* uiModule = StructsFramework.Instance()->GetUIModule();
            if (uiModule == null) { return; }

            UI3DModule* ui3DModule = uiModule->GetUI3DModule();
            if (ui3DModule == null) { return; }

            AddonNamePlate* addon = (AddonNamePlate*)Plugin.GameGui.GetAddonByName("NamePlate", 1).Address;
            if (addon == null) { return; }

            RaptureAtkModule* atkModule = uiModule->GetRaptureAtkModule();
            if (atkModule == null || atkModule->AtkModule.AtkArrayDataHolder.StringArrayCount <= NameplateDataArrayIndex) { return; }

            StringArrayData* stringArray = atkModule->AtkModule.AtkArrayDataHolder.StringArrays[NameplateDataArrayIndex];
            Span<NamePlateInfo> infoArray = atkModule->NamePlateInfoEntries;
            Camera camera = Control.Instance()->CameraManager.Camera->CameraBase.SceneCamera;

            IGameObject? target = Plugin.TargetManager.Target;
            bool foundTarget = false;
            NameplateData? targetData = null;

            _data = new List<NameplateData>();
            int activeCount = ui3DModule->NamePlateObjectInfoCount;

            for (int i = 0; i < activeCount; i++)
            {
                try
                {
                    ObjectInfo* objectInfo = ui3DModule->NamePlateObjectInfoPointers[i];
                    if (objectInfo == null || objectInfo->NamePlateIndex >= NameplateCount) { continue; }

                    // actor
                    StructsGameObject* obj = objectInfo->GameObject;
                    if (obj == null) { continue; }

                    bool isTarget = false;
                    IGameObject? gameObject = Plugin.ObjectTable.CreateObjectReference(new IntPtr(obj));
                    if (target != null && new IntPtr(obj) == target.Address)
                    {
                        isTarget = true;
                        foundTarget = true;
                    }

                    // ui nameplate
                    NamePlateObject nameplateObject = addon->NamePlateObjectArray[objectInfo->NamePlateIndex];

                    // position
                    Vector2 screenPos = new Vector2(
                        nameplateObject.RootComponentNode->AtkResNode.X + nameplateObject.RootComponentNode->AtkResNode.Width / 2f,
                        nameplateObject.RootComponentNode->AtkResNode.Y + nameplateObject.RootComponentNode->AtkResNode.Height
                    );
                    screenPos = ClampScreenPosition(screenPos);

                    Vector3 worldPos = new Vector3(obj->Position.X, obj->Position.Y + obj->Height * 2.2f, obj->Position.Z);

                    // distance
                    float distance = Vector3.Distance(camera.Object.Position, worldPos);

                    // name
                    NamePlateInfo info = infoArray[objectInfo->NamePlateIndex];
                    string name = info.Name.ToString();

                    // title
                    string title = info.Title.ToString();
                    bool isTitlePrefix = info.IsPrefixTitle;

                    // Get the title from Honorific, if it exists
                    TitleData? customTitleData = HonorificHelper.Instance?.GetTitle(gameObject);
                    if (customTitleData != null)
                    {
                        title = customTitleData.Title;
                        isTitlePrefix = customTitleData.IsPrefix;
                    }

                    // Merge final rendered game nameplate text & colors (compatible with INamePlateGui & Honorific)
                    string extraText = "";
                    ColoredTextSegment[]? nameSegments = null;
                    ColoredTextSegment[]? titleSegments = null;
                    ColoredTextSegment[][]? extraLinesSegments = null;
                    if (_config.UseRenderedNameplateText)
                    {
                        ApplyRenderedNameplateText(
                            objectInfo->NamePlateIndex,
                            nameplateObject,
                            gameObject,
                            ref name,
                            ref title,
                            out extraText,
                            out nameSegments,
                            out titleSegments,
                            out extraLinesSegments
                        );
                    }

                    // state icon
                    int iconId = 0;
                    AtkUldAsset* textureInfo = nameplateObject.NameIcon->PartsList->Parts[nameplateObject.NameIcon->PartId].UldAsset;
                    if (textureInfo != null && textureInfo->AtkTexture.Resource != null)
                    {
                        iconId = (int)textureInfo->AtkTexture.Resource->IconId;
                    }

                    // order
                    int arrayIndex = 200 + (activeCount - nameplateObject.Priority - 1);
                    string order = "";
                    try
                    {
                        if (stringArray->AtkArrayData.Size > arrayIndex && stringArray->StringArray[arrayIndex].HasValue)
                        {
                            order = MemoryHelper.ReadSeStringNullTerminated(new IntPtr(stringArray->StringArray[arrayIndex])).ToString();
                        }
                    }
                    catch { }

                    NameplateData data = new NameplateData(
                        gameObject,
                        name,
                        title,
                        isTitlePrefix,
                        iconId,
                        order,
                        (ObjectKind)obj->ObjectKind,
                        obj->SubKind,
                        screenPos,
                        worldPos,
                        distance,
                        false,
                        extraText,
                        nameSegments,
                        titleSegments,
                        extraLinesSegments
                    );

                    if (isTarget)
                    {
                        targetData = data;
                    }
                    else
                    {
                        _data.Add(data);
                    }

                    _cache.Add(obj->GetGameObjectId().ObjectId, data);
                }
                catch { }
            }

            _data.Reverse();

            // add target nameplate last
            if (foundTarget && targetData.HasValue)
            {
                _data.Add(targetData.Value);
            }
            // create nameplate for target?
            else if (_config.AlwaysShowTargetNameplate && target != null && !foundTarget)
            {
                StructsGameObject* obj = (StructsGameObject*)target.Address;
                NameplateData? cachedData = _cache[(uint)target.GameObjectId];

                Vector3 worldPos = new Vector3(target.Position.X, target.Position.Y + obj->Height * 2.2f, target.Position.Z);
                float distance = Vector3.Distance(camera.Object.Position, worldPos);

                Plugin.GameGui.WorldToScreen(worldPos, out Vector2 screenPos);
                screenPos = ClampScreenPosition(screenPos);

                targetData = new NameplateData(
                    target,
                    cachedData?.Name ?? target.Name.ToString(),
                    cachedData?.Title ?? "",
                    cachedData?.IsTitlePrefix ?? true,
                    cachedData?.NamePlateIconId ?? 0,
                    cachedData?.Order ?? "",
                    target.ObjectKind,
                    target.SubKind,
                    screenPos,
                    worldPos,
                    distance,
                    true,
                    cachedData?.ExtraText ?? "",
                    cachedData?.NameSegments,
                    cachedData?.TitleSegments,
                    cachedData?.ExtraLinesSegments
                );

                _data.Add(targetData.Value);
            }
        }

        private Vector2 ClampScreenPosition(Vector2 pos)
        {
            if (!_config.ClampToScreen) { return pos; }

            Vector2 screenSize = ImGui.GetMainViewport().Size;
            Vector2 nameplateSize = _averageNameplateSize / 2f;
            float margin = 20;

            if (pos.X + nameplateSize.X > screenSize.X)
            {
                pos.X = screenSize.X - nameplateSize.X - margin;
            }
            else if (pos.X - nameplateSize.X < 0)
            {
                pos.X = nameplateSize.X + margin;
            }

            if (pos.Y + nameplateSize.Y > screenSize.Y)
            {
                pos.Y = screenSize.Y - nameplateSize.Y - margin;
            }
            else if (pos.Y - nameplateSize.Y < 0)
            {
                pos.Y = nameplateSize.Y + margin;
            }

            return pos;
        }

        private unsafe void ApplyRenderedNameplateText(
            int slotIndex,
            NamePlateObject nameplateObject,
            IGameObject? gameObject,
            ref string name,
            ref string title,
            out string extraText,
            out ColoredTextSegment[]? nameSegments,
            out ColoredTextSegment[]? titleSegments,
            out ColoredTextSegment[][]? extraLinesSegments)
        {
            extraText = "";
            nameSegments = null;
            titleSegments = null;
            extraLinesSegments = null;

            try
            {
                if (nameplateObject.NameText == null)
                {
                    return;
                }

                ReadOnlySpan<byte> rawBytes = nameplateObject.NameText->NodeText.AsSpan();
                if (rawBytes.IsEmpty)
                {
                    return;
                }

                string rawName = name;
                string rawTitle = title;
                string fcTag = gameObject is ICharacter character ? character.CompanyTag.ToString() : "";

                ulong byteHash = ComputeFnv1a64(rawBytes);
                if (slotIndex >= 0 && slotIndex < _renderedTextCache.Length)
                {
                    ref RenderedNameplateCacheEntry cached = ref _renderedTextCache[slotIndex];
                    if (cached.Valid &&
                        cached.ByteLength == rawBytes.Length &&
                        cached.ByteHash == byteHash &&
                        string.Equals(cached.RawName, rawName, StringComparison.Ordinal) &&
                        string.Equals(cached.RawTitle, rawTitle, StringComparison.Ordinal) &&
                        string.Equals(cached.FcTag, fcTag, StringComparison.Ordinal))
                    {
                        name = cached.Name;
                        title = cached.Title;
                        extraText = cached.ExtraText;
                        nameSegments = cached.NameSegments;
                        titleSegments = cached.TitleSegments;
                        extraLinesSegments = cached.ExtraLinesSegments;
                        return;
                    }
                }

                SeString rendered = SeString.Parse(rawBytes);
                List<ParsedLine> lines = ExtractColoredLines(rendered);
                if (lines.Count == 0)
                {
                    return;
                }

                int nameLineIndex = -1;
                if (!string.IsNullOrEmpty(rawName))
                {
                    for (int i = 0; i < lines.Count; i++)
                    {
                        if (lines[i].PlainText.Contains(rawName, StringComparison.Ordinal))
                        {
                            nameLineIndex = i;
                            break;
                        }
                    }
                }

                if (nameLineIndex >= 0)
                {
                    ParsedLine cleanedNameLine = StripFreeCompanyTag(lines[nameLineIndex], fcTag);
                    if (!string.IsNullOrEmpty(cleanedNameLine.PlainText))
                    {
                        if (!string.Equals(cleanedNameLine.PlainText, rawName, StringComparison.Ordinal))
                        {
                            name = cleanedNameLine.PlainText;
                        }
                        if (cleanedNameLine.HasColor)
                        {
                            nameSegments = cleanedNameLine.Segments;
                        }
                    }
                }

                List<string> extraLines = new List<string>();
                List<ColoredTextSegment[]?> extraSegmentsList = new List<ColoredTextSegment[]?>();
                bool anyExtraColored = false;

                for (int i = 0; i < lines.Count; i++)
                {
                    if (i == nameLineIndex)
                    {
                        continue;
                    }

                    ParsedLine parsedLine = lines[i];
                    string line = parsedLine.PlainText;

                    if (TryUnwrapTitle(parsedLine, out ParsedLine unwrapped))
                    {
                        if (string.Equals(unwrapped.PlainText, title, StringComparison.Ordinal))
                        {
                            if (unwrapped.HasColor)
                            {
                                titleSegments = unwrapped.Segments;
                            }
                            continue;
                        }

                        if (string.IsNullOrEmpty(title))
                        {
                            title = unwrapped.PlainText;
                            if (unwrapped.HasColor)
                            {
                                titleSegments = unwrapped.Segments;
                            }
                            continue;
                        }

                        extraLines.Add(line);
                        extraSegmentsList.Add(parsedLine.HasColor ? parsedLine.Segments : null);
                        anyExtraColored |= parsedLine.HasColor;
                        continue;
                    }

                    if (!string.IsNullOrEmpty(title))
                    {
                        if (string.Equals(line, title, StringComparison.Ordinal))
                        {
                            if (parsedLine.HasColor)
                            {
                                titleSegments = parsedLine.Segments;
                            }
                            continue;
                        }

                        ParsedLine strippedTitleLine = StripWrappedTitle(parsedLine, title, out ParsedLine? extractedTitle);
                        if (!string.Equals(strippedTitleLine.PlainText, line, StringComparison.Ordinal))
                        {
                            if (extractedTitle.HasValue && extractedTitle.Value.HasColor)
                            {
                                titleSegments = extractedTitle.Value.Segments;
                            }
                            if (!string.IsNullOrEmpty(strippedTitleLine.PlainText))
                            {
                                extraLines.Add(strippedTitleLine.PlainText);
                                extraSegmentsList.Add(strippedTitleLine.HasColor ? strippedTitleLine.Segments : null);
                                anyExtraColored |= strippedTitleLine.HasColor;
                            }
                            continue;
                        }
                    }

                    extraLines.Add(line);
                    extraSegmentsList.Add(parsedLine.HasColor ? parsedLine.Segments : null);
                    anyExtraColored |= parsedLine.HasColor;
                }

                if (extraLines.Count > 0)
                {
                    extraText = string.Join("\n", extraLines);
                    if (anyExtraColored)
                    {
                        extraLinesSegments = new ColoredTextSegment[extraLines.Count][];
                        for (int i = 0; i < extraLines.Count; i++)
                        {
                            extraLinesSegments[i] = extraSegmentsList[i] ?? new[] { new ColoredTextSegment(extraLines[i], null, null) };
                        }
                    }
                }

                if (slotIndex >= 0 && slotIndex < _renderedTextCache.Length)
                {
                    _renderedTextCache[slotIndex] = new RenderedNameplateCacheEntry
                    {
                        Valid = true,
                        ByteLength = rawBytes.Length,
                        ByteHash = byteHash,
                        RawName = rawName,
                        RawTitle = rawTitle,
                        FcTag = fcTag,
                        Name = name,
                        Title = title,
                        ExtraText = extraText,
                        NameSegments = nameSegments,
                        TitleSegments = titleSegments,
                        ExtraLinesSegments = extraLinesSegments
                    };
                }
            }
            catch { }
        }

        private static ulong ComputeFnv1a64(ReadOnlySpan<byte> bytes)
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < bytes.Length; i++)
            {
                hash ^= bytes[i];
                hash *= 1099511628211UL;
            }
            return hash;
        }

        private readonly struct ParsedLine
        {
            public readonly string PlainText;
            public readonly ColoredTextSegment[] Segments;
            public readonly bool HasColor;

            public ParsedLine(string plainText, ColoredTextSegment[] segments, bool hasColor)
            {
                PlainText = plainText;
                Segments = segments;
                HasColor = hasColor;
            }
        }

        private struct RenderedNameplateCacheEntry
        {
            public bool Valid;
            public int ByteLength;
            public ulong ByteHash;
            public string RawName;
            public string RawTitle;
            public string FcTag;
            public string Name;
            public string Title;
            public string ExtraText;
            public ColoredTextSegment[]? NameSegments;
            public ColoredTextSegment[]? TitleSegments;
            public ColoredTextSegment[][]? ExtraLinesSegments;
        }

        private static List<ParsedLine> ExtractColoredLines(SeString seString)
        {
            List<ParsedLine> result = new List<ParsedLine>();
            List<ColoredTextSegment> currentSegments = new List<ColoredTextSegment>();
            Stack<uint?> fgStack = new Stack<uint?>();
            Stack<uint?> glowStack = new Stack<uint?>();
            uint? currentFg = null;
            uint? currentGlow = null;

            void PushFg(uint? abgr)
            {
                fgStack.Push(currentFg);
                currentFg = abgr;
            }

            void PopFg()
            {
                currentFg = fgStack.Count > 0 ? fgStack.Pop() : null;
            }

            void PushGlow(uint? abgr)
            {
                glowStack.Push(currentGlow);
                currentGlow = abgr;
            }

            void PopGlow()
            {
                currentGlow = glowStack.Count > 0 ? glowStack.Pop() : null;
            }

            void FlushLine()
            {
                ParsedLine line = BuildTrimmedLine(currentSegments);
                if (line.PlainText.Length > 0)
                {
                    result.Add(line);
                }
                currentSegments.Clear();
            }

            void AppendSegment(string text)
            {
                if (text.Length == 0) { return; }
                if (currentSegments.Count > 0)
                {
                    ColoredTextSegment last = currentSegments[^1];
                    if (last.ForegroundAbgr == currentFg && last.GlowAbgr == currentGlow)
                    {
                        currentSegments[^1] = new ColoredTextSegment(last.Text + text, currentFg, currentGlow);
                        return;
                    }
                }
                currentSegments.Add(new ColoredTextSegment(text, currentFg, currentGlow));
            }

            StringBuilder sb = new StringBuilder();
            foreach (Payload payload in seString.Payloads)
            {
                if (payload is NewLinePayload)
                {
                    FlushLine();
                }
                else if (payload is UIForegroundPayload fgPayload)
                {
                    if (fgPayload.IsEnabled)
                    {
                        PushFg(fgPayload.ABGR);
                    }
                    else
                    {
                        PopFg();
                    }
                }
                else if (payload is UIGlowPayload glowPayload)
                {
                    if (glowPayload.IsEnabled)
                    {
                        PushGlow(glowPayload.ABGR);
                    }
                    else
                    {
                        PopGlow();
                    }
                }
                else if (payload is RawPayload rawPayload)
                {
                    if (TryParseRgbColorPayload(rawPayload.Data, out bool isForeground, out bool isGlow, out bool isPop, out bool reuseCurrent, out uint abgr))
                    {
                        if (isForeground)
                        {
                            if (isPop) { PopFg(); }
                            else if (reuseCurrent) { PushFg(currentFg); }
                            else { PushFg(abgr); }
                        }
                        else if (isGlow)
                        {
                            if (isPop) { PopGlow(); }
                            else if (reuseCurrent) { PushGlow(currentGlow); }
                            else { PushGlow(abgr); }
                        }
                    }
                }
                else if (payload is TextPayload textPayload && !string.IsNullOrEmpty(textPayload.Text))
                {
                    sb.Clear();
                    foreach (char c in textPayload.Text)
                    {
                        if (c == '\n')
                        {
                            AppendSegment(sb.ToString());
                            sb.Clear();
                            FlushLine();
                            continue;
                        }
                        if (c == '\r' || (c >= '\uE000' && c <= '\uF8FF'))
                        {
                            continue;
                        }
                        sb.Append(c);
                    }
                    AppendSegment(sb.ToString());
                }
            }

            FlushLine();
            return result;
        }

        private static bool TryParseRgbColorPayload(
            byte[] data,
            out bool isForeground,
            out bool isGlow,
            out bool isPop,
            out bool reuseCurrent,
            out uint abgr)
        {
            isForeground = false;
            isGlow = false;
            isPop = false;
            reuseCurrent = false;
            abgr = 0;

            // FFXIV SeString direct color macros:
            // 0x13 = MacroCode.Color (B8G8R8A8 foreground, used by Lumina PushColorRgba / Honorific)
            // 0x14 = MacroCode.EdgeColor (B8G8R8A8 outline/glow, used by Lumina PushEdgeColorRgba / Honorific)
            if (data == null || data.Length < 4 || data[0] != 0x02 || data[^1] != 0x03)
            {
                return false;
            }

            byte chunkType = data[1];
            if (chunkType == 0x13)
            {
                isForeground = true;
            }
            else if (chunkType == 0x14)
            {
                isGlow = true;
            }
            else
            {
                return false;
            }

            // Pop payload: 0xEC = stackcolor (or empty payload)
            if (data.Length == 4 || (data.Length >= 5 && data[3] == 0xEC))
            {
                isPop = true;
                return true;
            }

            int offset = 3;
            int end = data.Length - 1;
            if (!TryDecodeSeStringUInt(data, ref offset, end, out uint rawColor))
            {
                return false;
            }

            if (rawColor == 0)
            {
                reuseCurrent = true;
                return true;
            }

            // B8G8R8A8 (0xAARRGGBB as 32-bit uint) -> ImGui ABGR (0xAABBGGRR)
            uint a = (rawColor >> 24) & 0xFF;
            uint r = (rawColor >> 16) & 0xFF;
            uint g = (rawColor >> 8) & 0xFF;
            uint b = rawColor & 0xFF;
            if (a == 0)
            {
                a = 0xFF;
            }

            abgr = (a << 24) | (b << 16) | (g << 8) | r;
            return true;
        }

        private static bool TryDecodeSeStringUInt(byte[] data, ref int offset, int end, out uint value)
        {
            value = 0;
            if (offset >= end)
            {
                return false;
            }

            byte marker = data[offset++];
            if (marker < 0xD0)
            {
                value = (uint)(marker - 1);
                return true;
            }

            if (marker < 0xF0 || marker > 0xFE)
            {
                return false;
            }

            uint result = 0;
            for (int shift = 24; shift >= 0; shift -= 8)
            {
                int bit = 1 << (shift / 8);
                if ((marker & bit) != 0)
                {
                    if (offset >= end)
                    {
                        return false;
                    }
                    result |= (uint)data[offset++] << shift;
                }
            }

            value = result;
            return true;
        }

        private static ParsedLine BuildTrimmedLine(List<ColoredTextSegment> segments)
        {
            if (segments.Count == 0)
            {
                return new ParsedLine("", Array.Empty<ColoredTextSegment>(), false);
            }

            int startSeg = 0;
            int endSeg = segments.Count - 1;

            while (startSeg <= endSeg && string.IsNullOrWhiteSpace(segments[startSeg].Text))
            {
                startSeg++;
            }
            while (endSeg >= startSeg && string.IsNullOrWhiteSpace(segments[endSeg].Text))
            {
                endSeg--;
            }

            if (startSeg > endSeg)
            {
                return new ParsedLine("", Array.Empty<ColoredTextSegment>(), false);
            }

            List<ColoredTextSegment> trimmed = new List<ColoredTextSegment>(endSeg - startSeg + 1);
            StringBuilder plain = new StringBuilder();
            bool hasColor = false;

            for (int i = startSeg; i <= endSeg; i++)
            {
                ColoredTextSegment seg = segments[i];
                string text = seg.Text;
                if (i == startSeg) { text = text.TrimStart(); }
                if (i == endSeg) { text = text.TrimEnd(); }
                if (text.Length == 0) { continue; }

                trimmed.Add(new ColoredTextSegment(text, seg.ForegroundAbgr, seg.GlowAbgr));
                plain.Append(text);
                if (seg.ForegroundAbgr.HasValue || seg.GlowAbgr.HasValue)
                {
                    hasColor = true;
                }
            }

            return new ParsedLine(plain.ToString(), trimmed.ToArray(), hasColor);
        }

        private static ParsedLine SliceLine(ParsedLine line, int startIndex, int length)
        {
            if (length <= 0 || startIndex < 0 || startIndex >= line.PlainText.Length)
            {
                return new ParsedLine("", Array.Empty<ColoredTextSegment>(), false);
            }

            int endIndex = Math.Min(startIndex + length, line.PlainText.Length);
            List<ColoredTextSegment> sliced = new List<ColoredTextSegment>();
            int cursor = 0;

            foreach (ColoredTextSegment seg in line.Segments)
            {
                int segStart = cursor;
                int segEnd = cursor + seg.Text.Length;
                cursor = segEnd;

                int overlapStart = Math.Max(segStart, startIndex);
                int overlapEnd = Math.Min(segEnd, endIndex);
                if (overlapStart < overlapEnd)
                {
                    string part = seg.Text.Substring(overlapStart - segStart, overlapEnd - overlapStart);
                    sliced.Add(new ColoredTextSegment(part, seg.ForegroundAbgr, seg.GlowAbgr));
                }
            }

            return BuildTrimmedLine(sliced);
        }

        private static ParsedLine RemoveRange(ParsedLine line, int removeStart, int removeLength)
        {
            if (removeLength <= 0 || removeStart < 0 || removeStart >= line.PlainText.Length)
            {
                return line;
            }

            int removeEnd = Math.Min(removeStart + removeLength, line.PlainText.Length);
            List<ColoredTextSegment> kept = new List<ColoredTextSegment>();
            int cursor = 0;

            foreach (ColoredTextSegment seg in line.Segments)
            {
                int segStart = cursor;
                int segEnd = cursor + seg.Text.Length;
                cursor = segEnd;

                if (segEnd <= removeStart || segStart >= removeEnd)
                {
                    kept.Add(seg);
                }
                else
                {
                    if (segStart < removeStart)
                    {
                        kept.Add(new ColoredTextSegment(seg.Text.Substring(0, removeStart - segStart), seg.ForegroundAbgr, seg.GlowAbgr));
                    }
                    if (segEnd > removeEnd)
                    {
                        kept.Add(new ColoredTextSegment(seg.Text.Substring(removeEnd - segStart), seg.ForegroundAbgr, seg.GlowAbgr));
                    }
                }
            }

            return BuildTrimmedLine(kept);
        }

        private static ParsedLine StripFreeCompanyTag(ParsedLine line, string fcTag)
        {
            if (string.IsNullOrEmpty(fcTag))
            {
                return line;
            }

            ParsedLine result = line;
            string[] patterns = { $"«{fcTag}»", $"<{fcTag}>" };
            foreach (string pattern in patterns)
            {
                int idx = result.PlainText.IndexOf(pattern, StringComparison.Ordinal);
                while (idx >= 0)
                {
                    int removeStart = idx;
                    int removeLen = pattern.Length;
                    if (removeStart > 0 && result.PlainText[removeStart - 1] == ' ')
                    {
                        removeStart--;
                        removeLen++;
                    }
                    result = RemoveRange(result, removeStart, removeLen);
                    idx = result.PlainText.IndexOf(pattern, StringComparison.Ordinal);
                }
            }

            return result;
        }

        private static bool TryUnwrapTitle(ParsedLine line, out ParsedLine unwrapped)
        {
            unwrapped = default;
            string text = line.PlainText;
            if (text.Length < 3)
            {
                return false;
            }

            if ((text[0] == '《' && text[^1] == '》' && text.IndexOf('》', 1) == text.Length - 1) ||
                (text[0] == '<' && text[^1] == '>' && text.IndexOf('>', 1) == text.Length - 1))
            {
                unwrapped = SliceLine(line, 1, text.Length - 2);
                return unwrapped.PlainText.Length > 0;
            }

            return false;
        }

        private static ParsedLine StripWrappedTitle(ParsedLine line, string title, out ParsedLine? extractedTitle)
        {
            extractedTitle = null;
            string[] patterns = { $"《{title}》", $"<{title}>" };
            foreach (string pattern in patterns)
            {
                int idx = line.PlainText.IndexOf(pattern, StringComparison.Ordinal);
                if (idx >= 0)
                {
                    extractedTitle = SliceLine(line, idx + 1, pattern.Length - 2);
                    return RemoveRange(line, idx, pattern.Length);
                }
            }

            return line;
        }
    }

    #region utils
    public class NameplatesCache
    {

        private int _limit;
        private Dictionary<uint, NameplateData> _dict;
        private Queue<uint> _queue;

        public NameplatesCache(int limit)
        {
            _limit = limit;
            _dict = new Dictionary<uint, NameplateData>(limit);
            _queue = new Queue<uint>(limit);
        }

        public void Add(uint key, NameplateData data)
        {
            if (key == 0 || key == 0xE0000000) { return; }

            if (_dict.Count == _limit)
            {
                uint oldestKey = _queue.Dequeue();
                _dict.Remove(oldestKey);
            }

            if (_dict.ContainsKey(key))
            {
                _dict[key] = data;
            }
            else
            {
                _dict.Add(key, data);
                _queue.Enqueue(key);
            }
        }

        public void Clear()
        {
            _dict.Clear();
            _queue.Clear();
        }

        public NameplateData? this[uint key]
        {
            get
            {
                if (_dict.TryGetValue(key, out NameplateData data))
                {
                    return data;
                }

                return null;
            }
        }
    }

    public readonly struct ColoredTextSegment
    {
        public readonly string Text;
        public readonly uint? ForegroundAbgr;
        public readonly uint? GlowAbgr;

        public ColoredTextSegment(string text, uint? foregroundAbgr, uint? glowAbgr)
        {
            Text = text;
            ForegroundAbgr = foregroundAbgr;
            GlowAbgr = glowAbgr;
        }
    }

    public struct NameplateData
    {
        public IGameObject? GameObject;
        public string Name;
        public string Title;
        public bool IsTitlePrefix;
        public int NamePlateIconId;
        public string Order;
        public ObjectKind Kind;
        public byte SubKind;
        public Vector2 ScreenPosition;
        public Vector3 WorldPosition;
        public float Distance;
        public bool IgnoreOcclusion;
        public string ExtraText;
        public ColoredTextSegment[]? NameSegments;
        public ColoredTextSegment[]? TitleSegments;
        public ColoredTextSegment[][]? ExtraLinesSegments;

        public NameplateData(
            IGameObject? gameObject,
            string name,
            string title,
            bool isTitlePrefix,
            int namePlateIconId,
            string order,
            ObjectKind kind,
            byte subKind,
            Vector2 screenPosition,
            Vector3 worldPosition,
            float distance,
            bool ignoreOcclusion = false,
            string extraText = "",
            ColoredTextSegment[]? nameSegments = null,
            ColoredTextSegment[]? titleSegments = null,
            ColoredTextSegment[][]? extraLinesSegments = null)
        {
            GameObject = gameObject;
            Name = name;
            Title = title;
            IsTitlePrefix = isTitlePrefix;
            NamePlateIconId = namePlateIconId;
            Order = order;
            Kind = kind;
            SubKind = subKind;
            ScreenPosition = screenPosition;
            WorldPosition = worldPosition;
            Distance = distance;
            IgnoreOcclusion = ignoreOcclusion;
            ExtraText = extraText;
            NameSegments = nameSegments;
            TitleSegments = titleSegments;
            ExtraLinesSegments = extraLinesSegments;
        }
    }
    #endregion
}
