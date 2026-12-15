using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace ZedTitanMech
{
    /// <summary>
    /// Stage 2B-38：机甲四路独立音效音量与静音设置弹窗。
    /// 1:1 复刻废土暗黑琥珀风 + 纯 GUI.Box 零闪退滑条（严禁 GUI.DrawTexture / new RectOffset / GUI.FocusControl），
    /// 支持滑条点击拖拽、滚轮微调、±10% 步进、单项静音记忆恢复、实时试听与一键预设。
    /// </summary>
    internal static class TitanAudioSettingsUI
    {
        internal static bool IsOpen { get; private set; }

        private const float WinW = 560f;
        private const float WinH = 422f;

        private static Rect _windowRect = new Rect(100f, 100f, WinW, WinH);
        private static float _openedAtUnscaled;
        private static float _blockWorldInputUntil;
        private static float _blockTabToggleUntil;

        private static int _draggingSliderIdx = -1;
        private static readonly int[] _lastNonZeroPct = { 45, 50, 60, 75 };
        private static bool _configDirty;
        private static float _nextSaveAt;

        // Lightweight preview audio rig
        private static GameObject _previewGo;
        private static AudioSource _previewSrc;
        private static float _previewStopAt = -1f;

        // Strong-referenced textures & styles (zero GUI.DrawTexture / zero RectOffset)
        private static bool _stylesReady;
        private static Font _uiFont;
        private static Font _lastAppliedFont;
        private static readonly List<Texture2D> _pinnedTex = new List<Texture2D>(20);

        private static GUIStyle _stPanelBg;
        private static GUIStyle _stHeaderBg;
        private static GUIStyle _stCardBg;
        private static GUIStyle _stBorder;
        private static GUIStyle _stBorderAmber;
        private static GUIStyle _stAccentAmber;
        private static GUIStyle _stTrackBg;
        private static GUIStyle _stFillAmber;
        private static GUIStyle _stKnobActive;
        private static GUIStyle _stKnobMuted;

        private static GUIStyle _stBtnNormal;
        private static GUIStyle _stBtnActive;
        private static GUIStyle _stBtnDanger;

        private static GUIStyle _stLblTitle;
        private static GUIStyle _stLblRich;
        private static GUIStyle _stLblRichRight;

        internal static void Open()
        {
            TitanAudioSynth.EnsureInitialized();
            CenterWindow();
            SyncNonZeroMemoryFromConfig();
            IsOpen = true;
            _draggingSliderIdx = -1;
            _openedAtUnscaled = Time.unscaledTime;
            ArmWorldInputShield(0.30f);
            ArmTabToggleShield(0.28f);
        }

        internal static void Close()
        {
            if (IsOpen)
            {
                ArmTabToggleShield(0.28f);
                ArmWorldInputShield(0.30f);
            }
            IsOpen = false;
            _draggingSliderIdx = -1;
            StopPreviewImmediate();
            FlushDirtyConfigImmediate();
            try { GUIUtility.keyboardControl = 0; } catch { }
        }

        internal static void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        internal static void Dispose()
        {
            IsOpen = false;
            _draggingSliderIdx = -1;
            _configDirty = false;
            StopPreviewImmediate();
            if (_previewGo != null)
            {
                try { UnityEngine.Object.Destroy(_previewGo); } catch { }
                _previewGo = null;
                _previewSrc = null;
            }
            for (int i = 0; i < _pinnedTex.Count; i++)
            {
                if (_pinnedTex[i] != null)
                {
                    try { UnityEngine.Object.Destroy(_pinnedTex[i]); } catch { }
                }
            }
            _pinnedTex.Clear();
            _stylesReady = false;
            _lastAppliedFont = null;
        }

        internal static void ArmWorldInputShield(float seconds = 0.28f)
        {
            float until = Time.unscaledTime + seconds;
            if (until > _blockWorldInputUntil)
                _blockWorldInputUntil = until;
        }

        internal static void ArmTabToggleShield(float seconds = 0.28f)
        {
            float until = Time.unscaledTime + seconds;
            if (until > _blockTabToggleUntil)
                _blockTabToggleUntil = until;
        }

        internal static bool ShouldBlockCharacterInput()
        {
            return IsOpen || Time.unscaledTime < _blockWorldInputUntil;
        }

        internal static bool ShouldBlockPlayerPanelToggle()
        {
            return IsOpen || Time.unscaledTime < _blockTabToggleUntil;
        }

        internal static bool IsScreenPointOverUI(Vector2 screenPointBottomLeft)
        {
            if (Time.unscaledTime < _blockWorldInputUntil) return true;
            if (!IsOpen) return false;
            Vector2 guiPt = new Vector2(screenPointBottomLeft.x, Screen.height - screenPointBottomLeft.y);
            Rect pad = new Rect(_windowRect.x - 4f, _windowRect.y - 4f, _windowRect.width + 8f, _windowRect.height + 8f);
            return pad.Contains(guiPt);
        }

        internal static void HandleUpdateHotkeys()
        {
            if (!IsOpen) return;
            if (Time.unscaledTime - _openedAtUnscaled < 0.08f) return;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab))
            {
                Close();
            }
        }

        internal static void TickPreviewAudio()
        {
            if (_previewSrc != null && _previewStopAt > 0f && Time.unscaledTime >= _previewStopAt)
            {
                StopPreviewImmediate();
            }
            if (_configDirty && Time.unscaledTime >= _nextSaveAt)
            {
                FlushDirtyConfigImmediate();
            }
        }

        internal static void DrawOnGUI()
        {
            if (!IsOpen) return;

            var preEv = Event.current;
            if (preEv != null)
            {
                if (preEv.type == EventType.KeyDown && (preEv.keyCode == KeyCode.Escape || preEv.keyCode == KeyCode.Tab))
                {
                    if (Time.unscaledTime - _openedAtUnscaled >= 0.08f)
                    {
                        preEv.Use();
                        Close();
                        return;
                    }
                    preEv.Use();
                }
                else if (preEv.keyCode == KeyCode.Tab || preEv.character == '\t')
                {
                    preEv.Use();
                }
            }

            if (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0) ||
                Input.GetMouseButton(1) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonUp(1))
            {
                ArmWorldInputShield(0.28f);
            }

            var ev = Event.current;
            if (ev != null && (ev.type == EventType.MouseUp || ev.type == EventType.Ignore || !Input.GetMouseButton(0)))
            {
                if (ev.type == EventType.MouseUp)
                    _draggingSliderIdx = -1;
                else if (ev.type != EventType.Layout && ev.type != EventType.Repaint && !Input.GetMouseButton(0))
                    _draggingSliderIdx = -1;
            }

            CenterWindow();
            EnsureStyles();

            Rect r = _windowRect;
            DrawBorderedBox(r, _stPanelBg, _stBorderAmber);
            GUI.Box(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, 40f), GUIContent.none, _stHeaderBg);
            GUI.Box(new Rect(r.x + 1f, r.y + 41f, r.width - 2f, 2f), GUIContent.none, _stAccentAmber);

            string title = TitanL10n.L(
                "机甲音效与音量设置",
                "機甲音效與音量設定",
                "Titan Mech Audio & Volume Settings");
            GUI.Label(new Rect(r.x + 14f, r.y + 6f, r.width - 144f, 28f), title, _stLblTitle);

            if (GUI.Button(new Rect(r.xMax - 122f, r.y + 7f, 110f, 26f),
                TitanL10n.L2("关闭 [ESC/TAB]", "Close [ESC/TAB]"), _stBtnDanger))
            {
                Close();
                return;
            }

            float padX = 12f;
            float cx = r.x + padX;
            float cw = r.width - padX * 2f;
            float cy = r.y + 49f;

            string subHint = TitanL10n.L(
                "<color=#9CA3AF>拖动滑条或滚轮微调立即生效并自动保存 · 0% 为彻底静音（已联动游戏总音效）</color>",
                "<color=#9CA3AF>拖動滑條或滾輪微調立即生效並自動儲存 · 0% 為徹底靜音（已連動遊戲總音效）</color>",
                "<color=#9CA3AF>Drag or scroll sliders to apply & save live · 0% mutes channel (linked to game SFX)</color>");
            GUI.Label(new Rect(cx, cy, cw, 20f), subHint, _stLblRich);
            cy += 25f;

            string[] names =
            {
                TitanL10n.L("1. 动力炉待机与轰鸣", "1. 動力爐待機與轟鳴", "1. Reactor Idle & Roar"),
                TitanL10n.L("2. 炮塔与底盘转向伺服", "2. 砲塔與底盤轉向伺服", "2. Turret & Leg Servo Whir"),
                TitanL10n.L("3. 双足迈步 / 履带与落地", "3. 雙足邁步 / 履帶與落地", "3. Steps, Tracks & Stomp"),
                TitanL10n.L("4. 武器开火 / 链锯与技能", "4. 武器開火 / 鏈鋸與技能", "4. Weapons, Saw & Pods"),
            };

            float cardH = 68f;
            float cardGap = 6f;
            float innerPadX = 10f;
            float innerW = cw - innerPadX * 2f;
            float topH = 22f;
            float stepW = 48f;
            float stepGap = 6f;
            float trackH = 24f;
            float trackW = innerW - (stepW + stepGap) * 2f;
            float knobW = 10f;
            float knobPad = 5f;
            float pctW = 86f;
            float muteW = 64f;
            float testW = 64f;

            for (int row = 0; row < 4; row++)
            {
                Rect card = new Rect(cx, cy, cw, cardH);
                DrawBorderedBox(card, _stCardBg, _stBorder, 3f, _stAccentAmber);

                int pct = GetChannelPct(row);
                if (ev != null && ev.type == EventType.ScrollWheel && card.Contains(ev.mousePosition))
                {
                    int delta = ev.delta.y < -0.01f ? 5 : (ev.delta.y > 0.01f ? -5 : 0);
                    if (delta != 0)
                    {
                        ArmWorldInputShield(0.25f);
                        SetChannelPct(row, pct + delta);
                        pct = GetChannelPct(row);
                        ev.Use();
                    }
                }

                float rx = card.x + innerPadX;
                float ryTop = card.y + 6f;
                float nameW = innerW - pctW - muteW - testW - 18f;

                GUI.Label(new Rect(rx, ryTop, nameW, topH), $"<color=#F2ECE1><b>{names[row]}</b></color>", _stLblRich);

                string pctTxt = pct <= 0
                    ? TitanL10n.L("<color=#F87171>静音 0%</color>", "<color=#F87171>靜音 0%</color>", "<color=#F87171>Muted 0%</color>")
                    : $"<color=#F5A623><b>{pct}%</b></color>";
                GUI.Label(new Rect(rx + nameW + 4f, ryTop, pctW, topH), pctTxt, _stLblRichRight);

                float muteX = card.xMax - innerPadX - testW - 6f - muteW;
                string muteCap = pct > 0
                    ? TitanL10n.L("静音", "靜音", "Mute")
                    : TitanL10n.L("恢复", "恢復", "Restore");
                if (GUI.Button(new Rect(muteX, ryTop, muteW, topH), muteCap, pct > 0 ? _stBtnNormal : _stBtnActive))
                {
                    ArmWorldInputShield(0.25f);
                    ToggleMuteChannel(row);
                    pct = GetChannelPct(row);
                }

                float testX = card.xMax - innerPadX - testW;
                if (GUI.Button(new Rect(testX, ryTop, testW, topH), TitanL10n.L("试听", "試聽", "Test"), _stBtnNormal))
                {
                    ArmWorldInputShield(0.25f);
                    PlayPreviewClip(row);
                }

                float ryBot = card.y + 35f;
                if (GUI.Button(new Rect(rx, ryBot, stepW, trackH), "-10%", _stBtnNormal))
                {
                    ArmWorldInputShield(0.25f);
                    SetChannelPct(row, pct - 10);
                    pct = GetChannelPct(row);
                }

                Rect trackRect = new Rect(rx + stepW + stepGap, ryBot, trackW, trackH);
                Rect hitRect = new Rect(trackRect.x - 3f, trackRect.y - 3f, trackRect.width + 6f, trackRect.height + 6f);
                if (ev != null)
                {
                    if (ev.type == EventType.MouseDown && ev.button == 0 && hitRect.Contains(ev.mousePosition))
                    {
                        _draggingSliderIdx = row;
                        ArmWorldInputShield(0.28f);
                        float ratio = Mathf.Clamp01((ev.mousePosition.x - (trackRect.x + knobPad)) / Mathf.Max(1f, trackRect.width - knobPad * 2f));
                        SetChannelPct(row, Mathf.RoundToInt(ratio * 100f));
                        pct = GetChannelPct(row);
                        ev.Use();
                    }
                    else if (ev.type == EventType.MouseDrag && _draggingSliderIdx == row)
                    {
                        ArmWorldInputShield(0.28f);
                        float ratio = Mathf.Clamp01((ev.mousePosition.x - (trackRect.x + knobPad)) / Mathf.Max(1f, trackRect.width - knobPad * 2f));
                        SetChannelPct(row, Mathf.RoundToInt(ratio * 100f));
                        pct = GetChannelPct(row);
                        ev.Use();
                    }
                }

                DrawBorderedBox(trackRect, _stTrackBg, _stBorder);
                float fillRatio = Mathf.Clamp01(pct * 0.01f);
                if (pct > 0)
                {
                    float fillW = Mathf.Max(6f, (trackRect.width - 4f) * fillRatio);
                    GUI.Box(new Rect(trackRect.x + 2f, trackRect.y + 2f, fillW, Mathf.Max(4f, trackRect.height - 4f)), GUIContent.none, _stFillAmber);
                }
                float knobX = Mathf.Clamp(
                    trackRect.x + 2f + (trackRect.width - knobW - 4f) * fillRatio,
                    trackRect.x + 2f,
                    trackRect.xMax - knobW - 2f);
                GUI.Box(new Rect(knobX, trackRect.y + 1f, knobW, trackRect.height - 2f), GUIContent.none, pct > 0 ? _stKnobActive : _stKnobMuted);

                if (GUI.Button(new Rect(trackRect.xMax + stepGap, ryBot, stepW, trackH), "+10%", _stBtnNormal))
                {
                    ArmWorldInputShield(0.25f);
                    SetChannelPct(row, pct + 10);
                }

                cy += cardH + cardGap;
            }

            cy += 2f;
            float pGap = 8f;
            float pW = (cw - pGap * 2f) / 3f;
            float pH = Mathf.Max(28f, r.yMax - cy - 11f);

            if (GUI.Button(new Rect(cx, cy, pW, pH), TitanL10n.L("全部静音 0%", "全部靜音 0%", "Mute All 0%"), _stBtnNormal))
            {
                ArmWorldInputShield(0.25f);
                ApplyPreset(0, 0, 0, 0,
                    TitanL10n.L("已将全部 4 路机甲音效调至 0%（彻底静音）。", "已將全部 4 路機甲音效調至 0%（徹底靜音）。", "All 4 mech audio channels muted (0%)."));
            }
            if (GUI.Button(new Rect(cx + pW + pGap, cy, pW, pH), TitanL10n.L("轻柔低噪 30%", "輕柔低噪 30%", "Quiet 30%"), _stBtnNormal))
            {
                ArmWorldInputShield(0.25f);
                ApplyPreset(30, 30, 35, 45,
                    TitanL10n.L("已切换轻柔低噪方案（动力30% · 伺服30% · 行走35% · 武器45%）。", "已切換輕柔低噪方案（動力30% · 伺服30% · 行走35% · 武器45%）。", "Applied Quiet preset (30% / 30% / 35% / 45%)."));
            }
            if (GUI.Button(new Rect(cx + (pW + pGap) * 2f, cy, pW, pH), TitanL10n.L("恢复默认推荐", "恢復預設推薦", "Reset Defaults"), _stBtnActive))
            {
                ArmWorldInputShield(0.25f);
                ApplyPreset(45, 50, 60, 75,
                    TitanL10n.L("已恢复默认推荐音量（动力45% · 伺服50% · 行走60% · 武器75%）。", "已恢復預設推薦音量（動力45% · 伺服50% · 行走60% · 武器75%）。", "Restored defaults (45% / 50% / 60% / 75%)."));
            }

            if (ev != null && r.Contains(ev.mousePosition) &&
                (ev.type == EventType.MouseDown || ev.type == EventType.MouseUp || ev.type == EventType.MouseDrag || ev.type == EventType.ScrollWheel))
            {
                ArmWorldInputShield(0.28f);
                ev.Use();
            }
        }

        private static ConfigEntry<int> GetEntry(int row)
        {
            switch (row)
            {
                case 0: return ZedTitanMechPlugin.CfgVolReactorPct;
                case 1: return ZedTitanMechPlugin.CfgVolServoPct;
                case 2: return ZedTitanMechPlugin.CfgVolMovementPct;
                default: return ZedTitanMechPlugin.CfgVolWeaponPct;
            }
        }

        private static int GetDefaultPct(int row)
        {
            switch (row)
            {
                case 0: return 45;
                case 1: return 50;
                case 2: return 60;
                default: return 75;
            }
        }

        internal static bool AreAllChannelsMuted()
        {
            return GetChannelPct(0) <= 0 && GetChannelPct(1) <= 0 && GetChannelPct(2) <= 0 && GetChannelPct(3) <= 0;
        }

        private static int GetChannelPct(int row)
        {
            var e = GetEntry(row);
            return e != null ? Mathf.Clamp(e.Value, 0, 100) : GetDefaultPct(row);
        }

        private static void SetChannelPct(int row, int newPct)
        {
            var e = GetEntry(row);
            if (e == null) return;
            int clamped = Mathf.Clamp(newPct, 0, 100);
            if (clamped > 0 && row >= 0 && row < _lastNonZeroPct.Length)
                _lastNonZeroPct[row] = clamped;
            if (e.Value != clamped)
            {
                e.Value = clamped;
                _configDirty = true;
                _nextSaveAt = Time.unscaledTime + 0.25f;
            }
            if (clamped <= 0)
            {
                StopPreviewImmediate();
            }
        }

        private static void ToggleMuteChannel(int row)
        {
            int cur = GetChannelPct(row);
            if (cur > 0)
            {
                _lastNonZeroPct[row] = cur;
                SetChannelPct(row, 0);
            }
            else
            {
                int restore = (_lastNonZeroPct[row] > 0) ? _lastNonZeroPct[row] : GetDefaultPct(row);
                SetChannelPct(row, restore);
            }
        }

        private static void ApplyPreset(int rPct, int sPct, int mPct, int wPct, string toastMsg)
        {
            SetChannelPct(0, rPct);
            SetChannelPct(1, sPct);
            SetChannelPct(2, mPct);
            SetChannelPct(3, wPct);
            FlushDirtyConfigImmediate();
            if (!string.IsNullOrEmpty(toastMsg))
                TitanMechManager.ShowToast(toastMsg, true);
        }

        private static void SyncNonZeroMemoryFromConfig()
        {
            for (int i = 0; i < 4; i++)
            {
                int cur = GetChannelPct(i);
                if (cur > 0) _lastNonZeroPct[i] = cur;
            }
        }

        private static void FlushDirtyConfigImmediate()
        {
            if (!_configDirty) return;
            _configDirty = false;
            try { ZedTitanMechPlugin.Instance?.Config?.Save(); } catch { }
        }

        private static void PlayPreviewClip(int row)
        {
            TitanAudioSynth.EnsureInitialized();
            StopPreviewImmediate();

            int pct = GetChannelPct(row);
            if (pct <= 0)
            {
                TitanMechManager.ShowToast(
                    TitanL10n.L("该通道当前已静音（0%），请先拉高滑条或点「恢复」后再试听。", "該通道當前已靜音（0%），請先拉高滑條或點「恢復」後再試聽。", "This channel is muted (0%). Raise the slider or click Restore to preview."),
                    false);
                return;
            }

            AudioClip clip;
            float baseVol;
            float scale;
            switch (row)
            {
                case 0:
                    clip = TitanAudioSynth.ClipReactorHum ?? TitanAudioSynth.ClipCoreFusionLoop;
                    baseVol = 0.72f;
                    scale = ZedTitanMechPlugin.GetReactorVolumeScale();
                    break;
                case 1:
                    clip = TitanAudioSynth.ClipServoWhir;
                    baseVol = 0.56f;
                    scale = ZedTitanMechPlugin.GetServoVolumeScale();
                    break;
                case 2:
                    clip = TitanAudioSynth.ClipMechStep;
                    baseVol = 0.58f;
                    scale = ZedTitanMechPlugin.GetMovementVolumeScale();
                    break;
                default:
                    clip = TitanAudioSynth.ClipVulcanShot;
                    baseVol = 0.72f;
                    scale = ZedTitanMechPlugin.GetWeaponVolumeScale();
                    break;
            }

            if (clip == null) return;
            float finalVol = Mathf.Clamp01(baseVol * scale);
            if (finalVol <= 0.001f)
            {
                TitanMechManager.ShowToast(
                    TitanL10n.L("游戏总音效音量为 0，无法试听！请先在游戏设置中提高音效音量。", "遊戲總音效音量為 0，無法試聽！請先在遊戲設定中提高音效音量。", "Game master SFX volume is 0. Increase game SFX volume to preview."),
                    false);
                return;
            }

            try
            {
                if (_previewGo == null)
                {
                    _previewGo = new GameObject("ZedTitanAudioPreview");
                    _previewGo.hideFlags = HideFlags.HideAndDontSave;
                    UnityEngine.Object.DontDestroyOnLoad(_previewGo);
                    _previewSrc = _previewGo.AddComponent<AudioSource>();
                    _previewSrc.playOnAwake = false;
                    _previewSrc.loop = false;
                    _previewSrc.spatialBlend = 0f;
                    _previewSrc.priority = 32;
                }
                ZedTitanMechPlugin.BindVanillaSfxMixer(_previewSrc);
                _previewSrc.clip = clip;
                _previewSrc.volume = finalVol;
                _previewSrc.pitch = 1.0f;
                _previewSrc.Play();
                _previewStopAt = Time.unscaledTime + 0.85f;
            }
            catch { }
        }

        private static void StopPreviewImmediate()
        {
            _previewStopAt = -1f;
            if (_previewSrc != null)
            {
                try { _previewSrc.Stop(); } catch { }
            }
        }

        private static void CenterWindow()
        {
            float w = Mathf.Min(WinW, Screen.width - 32f);
            float h = Mathf.Min(WinH, Screen.height - 32f);
            _windowRect = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        }

        private static Font ResolveFont()
        {
            try
            {
                var f = ToolSelectPanel.GetFont();
                if (f != null) return f;
            }
            catch { }
            try
            {
                var f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (f != null) return f;
            }
            catch { }
            try { return GUI.skin?.font; } catch { return null; }
        }

        private static Texture2D MakeSolidTex(Color col)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            Color32 c32 = (Color32)col;
            tex.SetPixels32(new[] { c32, c32, c32, c32 });
            tex.Apply(false, false);
            _pinnedTex.Add(tex);
            return tex;
        }

        private static GUIStyle MakeBoxStyle(Texture2D bg)
        {
            var st = new GUIStyle(GUI.skin.box);
            if (_uiFont != null) st.font = _uiFont;
            st.normal.background = bg;
            st.hover.background = bg;
            st.active.background = bg;
            st.focused.background = bg;
            st.alignment = TextAnchor.MiddleCenter;
            return st;
        }

        private static GUIStyle MakeLabelStyle(int fontSize, Color textCol, TextAnchor align)
        {
            var st = new GUIStyle(GUI.skin.label);
            if (_uiFont != null) st.font = _uiFont;
            st.fontSize = fontSize;
            st.alignment = align;
            st.wordWrap = false;
            st.normal.textColor = textCol;
            st.hover.textColor = textCol;
            st.active.textColor = textCol;
            st.focused.textColor = textCol;
            return st;
        }

        private static GUIStyle MakeBtnStyle(Texture2D normalBg, Texture2D hoverBg, Texture2D activeBg, Color textCol, Color hoverCol, int fontSize)
        {
            var st = new GUIStyle(GUI.skin.button);
            if (_uiFont != null) st.font = _uiFont;
            st.normal.background = normalBg;
            st.hover.background = hoverBg;
            st.active.background = activeBg;
            st.focused.background = normalBg;
            st.normal.textColor = textCol;
            st.hover.textColor = hoverCol;
            st.active.textColor = hoverCol;
            st.focused.textColor = textCol;
            st.alignment = TextAnchor.MiddleCenter;
            st.fontSize = fontSize;
            st.wordWrap = false;
            return st;
        }

        private static void EnsureStyles()
        {
            if (_uiFont == null)
                _uiFont = ResolveFont();

            if (_stylesReady)
            {
                if (_uiFont != null && _lastAppliedFont != _uiFont)
                {
                    _lastAppliedFont = _uiFont;
                    GUIStyle[] all = { _stPanelBg, _stHeaderBg, _stCardBg, _stBtnNormal, _stBtnActive, _stBtnDanger, _stLblTitle, _stLblRich, _stLblRichRight };
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] != null) all[i].font = _uiFont;
                    }
                }
                return;
            }
            _stylesReady = true;
            _lastAppliedFont = _uiFont;

            var texPanel = MakeSolidTex(new Color(0.075f, 0.080f, 0.090f, 0.98f));
            var texHeader = MakeSolidTex(new Color(0.115f, 0.110f, 0.105f, 1.00f));
            var texCard = MakeSolidTex(new Color(0.105f, 0.115f, 0.132f, 0.98f));
            var texBorder = MakeSolidTex(new Color(0.26f, 0.27f, 0.30f, 1.00f));
            var texBorderAmber = MakeSolidTex(new Color(0.88f, 0.54f, 0.16f, 1.00f));
            var texAccentAmber = MakeSolidTex(new Color(0.95f, 0.62f, 0.18f, 1.00f));

            var texTrack = MakeSolidTex(new Color(0.050f, 0.052f, 0.060f, 1.00f));
            var texFillAmber = MakeSolidTex(new Color(0.95f, 0.64f, 0.18f, 1.00f));
            var texKnobActive = MakeSolidTex(new Color(0.97f, 0.98f, 1.00f, 1.00f));
            var texKnobMuted = MakeSolidTex(new Color(0.45f, 0.48f, 0.52f, 1.00f));

            var texBtn = MakeSolidTex(new Color(0.19f, 0.21f, 0.25f, 1.00f));
            var texBtnH = MakeSolidTex(new Color(0.28f, 0.31f, 0.37f, 1.00f));
            var texBtnAct = MakeSolidTex(new Color(0.76f, 0.46f, 0.12f, 1.00f));
            var texBtnActH = MakeSolidTex(new Color(0.88f, 0.56f, 0.18f, 1.00f));
            var texBtnDanger = MakeSolidTex(new Color(0.56f, 0.17f, 0.16f, 1.00f));
            var texBtnDangerH = MakeSolidTex(new Color(0.72f, 0.23f, 0.21f, 1.00f));

            _stPanelBg = MakeBoxStyle(texPanel);
            _stHeaderBg = MakeBoxStyle(texHeader);
            _stCardBg = MakeBoxStyle(texCard);
            _stBorder = MakeBoxStyle(texBorder);
            _stBorderAmber = MakeBoxStyle(texBorderAmber);
            _stAccentAmber = MakeBoxStyle(texAccentAmber);
            _stTrackBg = MakeBoxStyle(texTrack);
            _stFillAmber = MakeBoxStyle(texFillAmber);
            _stKnobActive = MakeBoxStyle(texKnobActive);
            _stKnobMuted = MakeBoxStyle(texKnobMuted);

            _stBtnNormal = MakeBtnStyle(texBtn, texBtnH, texBtnAct, new Color(0.91f, 0.93f, 0.96f), Color.white, 12);
            _stBtnActive = MakeBtnStyle(texBtnAct, texBtnActH, texBtnActH, Color.white, Color.white, 12);
            _stBtnDanger = MakeBtnStyle(texBtnDanger, texBtnDangerH, texBtnDangerH, Color.white, Color.white, 12);

            _stLblTitle = MakeLabelStyle(15, new Color(0.98f, 0.85f, 0.55f), TextAnchor.MiddleLeft);
            _stLblRich = MakeLabelStyle(12, new Color(0.90f, 0.92f, 0.95f), TextAnchor.MiddleLeft);
            _stLblRichRight = MakeLabelStyle(12, new Color(0.95f, 0.72f, 0.32f), TextAnchor.MiddleRight);
        }

        private static void DrawBorderedBox(Rect r, GUIStyle fillStyle, GUIStyle borderStyle, float leftAccentW = 0f, GUIStyle leftAccentStyle = null)
        {
            GUI.Box(r, GUIContent.none, borderStyle);
            if (r.width > 2f && r.height > 2f)
            {
                GUI.Box(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), GUIContent.none, fillStyle);
                if (leftAccentW > 0f && leftAccentStyle != null && r.width > leftAccentW + 2f)
                {
                    GUI.Box(new Rect(r.x + 1f, r.y + 1f, leftAccentW, r.height - 2f), GUIContent.none, leftAccentStyle);
                }
            }
        }
    }
}
