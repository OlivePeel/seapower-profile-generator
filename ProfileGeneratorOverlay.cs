using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SeaPower;
using UnityEngine;

namespace SeaPowerProfileGenerator
{
    public sealed class ProfileGeneratorOverlay : MonoBehaviour
    {
        private sealed class UnitCatalogEntry
        {
            public string IniName;
            public string DisplayName;
            public string Category;
            public string ModName;
            public string ModRootPath;
            public bool IsLocalMod;
            public string SourceKindTag;
        }

        private sealed class ModFilterOption
        {
            public string Key;
            public string Label;
            public int Count;
            public bool IsLocalMod;
            public string SourceKindTag;
        }

        private sealed class FailureRecord
        {
            public UnitCatalogEntry Unit;
            public string DisplayName;
            public string IniName;
            public string Folder;
            public string Reason;
            public bool CaptureProfile;
            public bool CapturePlan;
        }

        private struct BatchWorkItem
        {
            public UnitCatalogEntry Unit;
            public bool CaptureProfile;
            public bool CapturePlan;
        }

        private const int PageSize = 120;
        private const string AllModsKey = "__ALL__";
        private const string BaseGameName = "Base Game";

        public static bool IsOpen { get; private set; }
        public static bool IsDragging { get; private set; }
        public static Rect WindowRect { get; private set; }

        private bool _visible;
        private Rect _windowRect = new Rect(40f, 40f, 920f, 580f);
        private Vector2 _dragOffset;

        private readonly List<UnitCatalogEntry> _allUnits = new List<UnitCatalogEntry>();
        private readonly List<UnitCatalogEntry> _filteredUnits = new List<UnitCatalogEntry>();
        private readonly List<ModFilterOption> _modOptions = new List<ModFilterOption>();

        private int _selectedModIndex;
        private string _selectedCategory = "All";
        private string _searchText = string.Empty;
        private int _currentPage;
        private Vector2 _unitScroll;
        private Vector2 _modScroll;

        private Coroutine _batchCoroutine;
        private bool _batchStopRequested;
        private int _batchCurrent;
        private int _batchTotal;
        private string _batchCurrentLabel = string.Empty;

        private readonly List<FailureRecord> _recentFailures = new List<FailureRecord>();
        private readonly Dictionary<string, string> _unitErrorByIni = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private bool _showFailureReport;
        private Vector2 _failureScroll;

        private string _hoverTooltipTitle;
        private string _hoverTooltipBody;

        private GUIStyle _titleStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _mutedStyle;
        private GUIStyle _statusStyle;
        private GUIStyle _statusErrorStyle;
        private GUIStyle _btnNormalStyle;
        private GUIStyle _btnActiveStyle;
        private GUIStyle _btnToggleOnStyle;
        private GUIStyle _btnToggleOffStyle;
        private GUIStyle _rowBoxStyle;
        private GUIStyle _errorBoxStyle;
        private GUIStyle _errorTitleStyle;
        private GUIStyle _errorItemStyle;
        private GUIStyle _tooltipTitleStyle;
        private GUIStyle _tooltipBodyStyle;

        private Texture2D _texBgDark;
        private Texture2D _texHeader;
        private Texture2D _texPanel;
        private Texture2D _texBtnNormal;
        private Texture2D _texBtnHover;
        private Texture2D _texBtnActive;
        private Texture2D _texToggleOn;
        private Texture2D _texToggleOff;
        private Texture2D _texBorder;
        private Texture2D _texTooltipBg;
        private Texture2D _texErrorBg;
        private Texture2D _texErrorBorder;

        private void Awake()
        {
            ProfileCaptureHelper.FixMeshNormals = false;
            WindowRect = _windowRect;
        }

        private void OnDisable()
        {
            _visible = false;
            IsOpen = false;
            IsDragging = false;
        }

        private void OnDestroy()
        {
            IsOpen = false;
            IsDragging = false;
            DestroyTex(ref _texBgDark);
            DestroyTex(ref _texHeader);
            DestroyTex(ref _texPanel);
            DestroyTex(ref _texBtnNormal);
            DestroyTex(ref _texBtnHover);
            DestroyTex(ref _texBtnActive);
            DestroyTex(ref _texToggleOn);
            DestroyTex(ref _texToggleOff);
            DestroyTex(ref _texBorder);
            DestroyTex(ref _texTooltipBg);
            DestroyTex(ref _texErrorBg);
            DestroyTex(ref _texErrorBorder);
        }

        private static void DestroyTex(ref Texture2D tex)
        {
            if (tex != null)
            {
                Destroy(tex);
                tex = null;
            }
        }

        private static Texture2D MakeSolidTex(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private void EnsureStyles()
        {
            if (_titleStyle != null && _texBgDark != null)
                return;

            _texBgDark = MakeSolidTex(new Color(0.11f, 0.13f, 0.17f, 0.97f));
            _texHeader = MakeSolidTex(new Color(0.17f, 0.22f, 0.29f, 1.0f));
            _texPanel = MakeSolidTex(new Color(0.14f, 0.17f, 0.22f, 0.96f));
            _texBtnNormal = MakeSolidTex(new Color(0.22f, 0.26f, 0.33f, 1.0f));
            _texBtnHover = MakeSolidTex(new Color(0.29f, 0.35f, 0.44f, 1.0f));
            _texBtnActive = MakeSolidTex(new Color(0.20f, 0.43f, 0.66f, 1.0f));
            _texToggleOn = MakeSolidTex(new Color(0.18f, 0.50f, 0.28f, 1.0f));
            _texToggleOff = MakeSolidTex(new Color(0.27f, 0.27f, 0.30f, 1.0f));
            _texBorder = MakeSolidTex(new Color(0.34f, 0.42f, 0.52f, 1.0f));
            _texTooltipBg = MakeSolidTex(new Color(0.07f, 0.09f, 0.12f, 0.98f));
            _texErrorBg = MakeSolidTex(new Color(0.32f, 0.10f, 0.11f, 0.97f));
            _texErrorBorder = MakeSolidTex(new Color(0.85f, 0.26f, 0.26f, 1.0f));

            _tooltipTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 12,
                wordWrap = true,
                normal = { textColor = Color.white }
            };

            _tooltipBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true,
                normal = { textColor = new Color(0.84f, 0.88f, 0.94f, 1f) }
            };

            _errorBoxStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(8, 8, 6, 6),
                margin = new RectOffset(0, 0, 2, 2),
                normal = { background = _texErrorBg }
            };

            _errorTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(1.0f, 0.78f, 0.78f, 1f) }
            };

            _errorItemStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true,
                normal = { textColor = new Color(1.0f, 0.88f, 0.88f, 1f) }
            };

            _statusErrorStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 11,
                wordWrap = true,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(1.0f, 0.84f, 0.84f, 1f) }
            };

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = Color.white }
            };

            _sectionStyle = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 12,
                normal = { textColor = new Color(0.86f, 0.91f, 0.98f, 1f) }
            };

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.92f, 0.94f, 0.97f, 1f) }
            };

            _mutedStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.72f, 0.76f, 0.82f, 1f) }
            };

            _statusStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = false,
                clipping = TextClipping.Clip,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.84f, 0.90f, 0.98f, 1f) }
            };

            _btnNormalStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 8, 4, 4),
                normal = { background = _texBtnNormal, textColor = Color.white },
                hover = { background = _texBtnHover, textColor = Color.white },
                active = { background = _texBtnActive, textColor = Color.white }
            };

            _btnActiveStyle = new GUIStyle(_btnNormalStyle)
            {
                fontStyle = FontStyle.Bold,
                normal = { background = _texBtnActive, textColor = Color.white },
                hover = { background = _texBtnActive, textColor = Color.white },
                active = { background = _texBtnActive, textColor = Color.white }
            };

            _btnToggleOnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 4, 4),
                normal = { background = _texToggleOn, textColor = Color.white },
                hover = { background = _texToggleOn, textColor = Color.white },
                active = { background = _texToggleOn, textColor = Color.white }
            };

            _btnToggleOffStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 4, 4),
                normal = { background = _texToggleOff, textColor = new Color(0.85f, 0.85f, 0.85f, 1f) },
                hover = { background = _texBtnHover, textColor = Color.white },
                active = { background = _texBtnActive, textColor = Color.white }
            };

            _rowBoxStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(6, 6, 4, 4),
                margin = new RectOffset(0, 0, 2, 2),
                normal = { background = _texPanel }
            };
        }

        private void Update()
        {
            if (KeyInput.ToggleShortcutPressed())
            {
                _visible = !_visible;
                IsOpen = _visible;
                if (!_visible)
                {
                    IsDragging = false;
                    GUIUtility.keyboardControl = 0;
                }
                else
                {
                    WindowRect = _windowRect;
                    if (_allUnits.Count == 0)
                        BuildUnitCatalog();
                }
            }
        }

        private static bool ShouldSkipIniFile(string iniName)
        {
            if (string.IsNullOrEmpty(iniName))
                return true;

            if (iniName.EndsWith("_variants", StringComparison.OrdinalIgnoreCase) ||
                iniName.EndsWith("_squadrons", StringComparison.OrdinalIgnoreCase) ||
                iniName.EndsWith("_damage", StringComparison.OrdinalIgnoreCase) ||
                iniName.StartsWith("shared_", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(iniName, "airlines", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(iniName, "carrier_airwings", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(iniName, "_info", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            return Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private void BuildUnitCatalog()
        {
            string prevSelectedModKey = (_selectedModIndex >= 0 && _selectedModIndex < _modOptions.Count)
                ? _modOptions[_selectedModIndex].Key
                : AllModsKey;

            _allUnits.Clear();
            _modOptions.Clear();

            var byIni = new Dictionary<string, UnitCatalogEntry>(StringComparer.OrdinalIgnoreCase);
            var activeRoots = new List<(string normRoot, string fullRoot, string modName, bool isBase, bool isLocalMod, string sourceTag)>();

            FileManager fm = Singleton<FileManager>.InstanceExists(false)
                ? Singleton<FileManager>.Instance
                : null;

            if (fm != null && fm.Directories != null)
            {
                foreach (SearchDirectory dir in fm.Directories)
                {
                    if (dir == null || !dir.IsChecked || dir.IsSettingsMod)
                        continue;

                    DirectoryInfo di = dir.DirectoryInfo;
                    if (di == null || !di.Exists)
                        continue;

                    bool isBase = string.Equals(di.Name, "original", StringComparison.OrdinalIgnoreCase) ||
                                  dir.Kind == LayerKind.Base;
                    bool isUser = !isBase && (string.Equals(di.Name, "user", StringComparison.OrdinalIgnoreCase) ||
                                  dir.Kind == LayerKind.User);
                    bool isSteam = !isBase && !isUser && (dir.IsSteam ||
                                   di.FullName.IndexOf("workshop", StringComparison.OrdinalIgnoreCase) >= 0);
                    bool isLocalMod = !isBase && !isUser && !isSteam &&
                                      ProfileCaptureHelper.IsLocalModDirectory(di.FullName);
                    string sourceTag = isBase ? "[Base]" : isUser ? "[User]" : isLocalMod ? "[Local]" : "[Workshop]";

                    string modName = isBase
                        ? BaseGameName
                        : (!string.IsNullOrWhiteSpace(dir.Name) ? dir.Name : di.Name);

                    string normRoot = NormalizePath(di.FullName);
                    activeRoots.Add((normRoot, di.FullName, modName, isBase, isLocalMod, sourceTag));
                }
            }

            string ResolveModInfo(string fullFilePath, out string modRootPath, out bool isLocalMod, out string sourceTag)
            {
                modRootPath = null;
                isLocalMod = false;
                sourceTag = "[Base]";
                if (string.IsNullOrEmpty(fullFilePath))
                    return BaseGameName;

                string normFile = NormalizePath(fullFilePath);
                for (int i = 0; i < activeRoots.Count; i++)
                {
                    var root = activeRoots[i];
                    if (normFile.StartsWith(root.normRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    {
                        modRootPath = root.isLocalMod ? root.fullRoot : null;
                        isLocalMod = root.isLocalMod;
                        sourceTag = root.sourceTag;
                        return root.modName;
                    }
                }

                modRootPath = ProfileCaptureHelper.ResolveModRootFromUnitFile(fullFilePath);
                isLocalMod = !string.IsNullOrEmpty(modRootPath);

                string modSource = fm != null ? fm.GetModSourceForFile(fullFilePath) : null;
                bool looksLikeWorkshop = fullFilePath.IndexOf("workshop", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isLocalMod)
                    sourceTag = "[Local]";
                else if (looksLikeWorkshop || (!string.IsNullOrWhiteSpace(modSource) && !string.Equals(modSource, "original", StringComparison.OrdinalIgnoreCase)))
                    sourceTag = "[Workshop]";
                else
                    sourceTag = "[Base]";

                if (!string.IsNullOrWhiteSpace(modSource) &&
                    !string.Equals(modSource, "original", StringComparison.OrdinalIgnoreCase))
                {
                    return modSource;
                }

                return !string.IsNullOrEmpty(modRootPath)
                    ? Path.GetFileName(modRootPath)
                    : BaseGameName;
            }

            // 1. Pull units indexed by Sea Power's UnitMetadataProvider.
            if (Singleton<UnitMetadataProvider>.InstanceExists(false) &&
                UnitMetadataProvider.Instance.UnitData != null)
            {
                foreach (var kvp in UnitMetadataProvider.Instance.UnitData)
                {
                    SimpleObjectParameters sop = kvp.Value.Item2;
                    if (sop == null || string.IsNullOrWhiteSpace(sop._objectIniName))
                        continue;

                    string iniName = sop._objectIniName.Trim();
                    if (ShouldSkipIniFile(iniName) || byIni.ContainsKey(iniName))
                        continue;

                    string folder = string.IsNullOrWhiteSpace(sop._objectIniFolder)
                        ? "vessels"
                        : sop._objectIniFolder.Trim().Trim('/', '\\');

                    string relPath = $"{folder}/{iniName}.ini";
                    string fullPath = fm != null ? fm.GetFile(relPath, LayerKind.All) : null;
                    string modName = ResolveModInfo(fullPath, out string modRootPath, out bool isLocalMod, out string sourceTag);

                    string category = ResolveCategoryFromIniAndFolder(sop._ini, folder);
                    string displayName = !string.IsNullOrWhiteSpace(sop.NativeDefaultName)
                        ? sop.NativeDefaultName
                        : iniName;

                    byIni[iniName] = new UnitCatalogEntry
                    {
                        IniName = iniName,
                        DisplayName = displayName,
                        Category = category,
                        ModName = modName,
                        ModRootPath = modRootPath,
                        IsLocalMod = isLocalMod,
                        SourceKindTag = sourceTag
                    };
                }
            }

            // 2. Scan active FileManager SearchDirectory folders to catch every mod unit on disk.
            string[] unitFolders = { "vessels", "aircraft", "land_units" };
            for (int r = 0; r < activeRoots.Count; r++)
            {
                var root = activeRoots[r];
                foreach (string subFolder in unitFolders)
                {
                    string folderPath = Path.Combine(root.fullRoot, subFolder);
                    if (!Directory.Exists(folderPath))
                        continue;

                    string[] files;
                    try
                    {
                        files = Directory.GetFiles(folderPath, "*.ini", SearchOption.TopDirectoryOnly);
                    }
                    catch
                    {
                        continue;
                    }

                    for (int f = 0; f < files.Length; f++)
                    {
                        string filePath = files[f];
                        string iniName = Path.GetFileNameWithoutExtension(filePath);
                        if (ShouldSkipIniFile(iniName))
                            continue;

                        // If this ini already exists via UnitData, prefer the winning layer resolution if GetFile points to this root.
                        string relPath = $"{subFolder}/{iniName}.ini";
                        string winningFullPath = fm != null ? fm.GetFile(relPath, LayerKind.All) : filePath;
                        string resolvedModName = ResolveModInfo(winningFullPath ?? filePath, out string resolvedRoot, out bool resolvedIsLocal, out string resolvedTag);

                        if (byIni.TryGetValue(iniName, out UnitCatalogEntry existing))
                        {
                            // Upgrade Unknown/Base Game attribution if this active layer owns the winning file.
                            if (string.Equals(existing.ModName, BaseGameName, StringComparison.OrdinalIgnoreCase) &&
                                !string.Equals(resolvedModName, BaseGameName, StringComparison.OrdinalIgnoreCase))
                            {
                                existing.ModName = resolvedModName;
                                existing.ModRootPath = resolvedRoot;
                                existing.IsLocalMod = resolvedIsLocal;
                                existing.SourceKindTag = resolvedTag;
                            }
                            continue;
                        }

                        IniHandler ini = null;
                        try
                        {
                            ini = Utils.openIniFile(relPath);
                        }
                        catch
                        {
                            ini = null;
                        }

                        string displayName = iniName;
                        if (ini != null)
                        {
                            string readName = ini.readValue("General", "DefaultName", "");
                            if (string.IsNullOrWhiteSpace(readName))
                                readName = ini.readValue("General", "Name", "");
                            if (!string.IsNullOrWhiteSpace(readName))
                                displayName = readName.Trim();
                        }

                        string category = ResolveCategoryFromIniAndFolder(ini, subFolder);
                        byIni[iniName] = new UnitCatalogEntry
                        {
                            IniName = iniName,
                            DisplayName = displayName,
                            Category = category,
                            ModName = resolvedModName,
                            ModRootPath = resolvedRoot,
                            IsLocalMod = resolvedIsLocal,
                            SourceKindTag = resolvedTag
                        };
                    }
                }
            }

            _allUnits.AddRange(byIni.Values);
            _allUnits.Sort((a, b) =>
            {
                int cmp = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : string.Compare(a.IniName, b.IniName, StringComparison.OrdinalIgnoreCase);
            });

            var modCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var modTags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var modLocal = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _allUnits.Count; i++)
            {
                UnitCatalogEntry entry = _allUnits[i];
                string key = string.IsNullOrEmpty(entry.ModName) ? BaseGameName : entry.ModName;
                modCounts[key] = modCounts.TryGetValue(key, out int c) ? c + 1 : 1;
                if (!modTags.ContainsKey(key))
                {
                    modTags[key] = entry.SourceKindTag ?? "[Base]";
                    modLocal[key] = entry.IsLocalMod;
                }
            }

            _modOptions.Add(new ModFilterOption
            {
                Key = AllModsKey,
                Label = $"All Mods ({_allUnits.Count})",
                Count = _allUnits.Count,
                IsLocalMod = false,
                SourceKindTag = string.Empty
            });

            if (modCounts.TryGetValue(BaseGameName, out int baseCount))
            {
                _modOptions.Add(new ModFilterOption
                {
                    Key = BaseGameName,
                    Label = $"{BaseGameName} [Base] ({baseCount})",
                    Count = baseCount,
                    IsLocalMod = false,
                    SourceKindTag = "[Base]"
                });
            }

            var otherMods = new List<string>();
            foreach (string modName in modCounts.Keys)
            {
                if (!string.Equals(modName, BaseGameName, StringComparison.OrdinalIgnoreCase))
                    otherMods.Add(modName);
            }
            otherMods.Sort(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < otherMods.Count; i++)
            {
                string modName = otherMods[i];
                int cnt = modCounts[modName];
                string tag = modTags.TryGetValue(modName, out string t) ? t : "[Workshop]";
                bool local = modLocal.TryGetValue(modName, out bool loc) && loc;
                _modOptions.Add(new ModFilterOption
                {
                    Key = modName,
                    Label = $"{modName} {tag} ({cnt})",
                    Count = cnt,
                    IsLocalMod = local,
                    SourceKindTag = tag
                });
            }

            // Ensure any checked non-settings mod still appears even if it currently had 0 units.
            var seenZeroMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < activeRoots.Count; i++)
            {
                var root = activeRoots[i];
                if (root.isBase || modCounts.ContainsKey(root.modName) || !seenZeroMods.Add(root.modName))
                    continue;
                _modOptions.Add(new ModFilterOption
                {
                    Key = root.modName,
                    Label = $"{root.modName} {root.sourceTag} (0)",
                    Count = 0,
                    IsLocalMod = root.isLocalMod,
                    SourceKindTag = root.sourceTag
                });
            }

            _selectedModIndex = 0;
            for (int i = 0; i < _modOptions.Count; i++)
            {
                if (string.Equals(_modOptions[i].Key, prevSelectedModKey, StringComparison.OrdinalIgnoreCase))
                {
                    _selectedModIndex = i;
                    break;
                }
            }

            ApplyFilters();
            ProfileCaptureHelper.LastStatusMessage = $"Indexed {_allUnits.Count} units across {Mathf.Max(0, _modOptions.Count - 1)} sources.";
        }

        private static string ResolveCategoryFromIniAndFolder(IniHandler ini, string folder)
        {
            if (ini != null)
            {
                string ut = ini.readValue("General", "UnitType", "");
                if (!string.IsNullOrWhiteSpace(ut) && !string.Equals(ut, "None", StringComparison.OrdinalIgnoreCase))
                    return ut.Trim();
            }

            if (string.Equals(folder, "aircraft", StringComparison.OrdinalIgnoreCase))
                return "Aircraft";
            if (string.Equals(folder, "land_units", StringComparison.OrdinalIgnoreCase))
                return "LandUnit";
            return "Vessel";
        }

        private void ApplyFilters()
        {
            _filteredUnits.Clear();
            string selectedModKey = (_selectedModIndex >= 0 && _selectedModIndex < _modOptions.Count)
                ? _modOptions[_selectedModIndex].Key
                : AllModsKey;
            bool filterByMod = !string.Equals(selectedModKey, AllModsKey, StringComparison.Ordinal);
            bool filterByCategory = !string.Equals(_selectedCategory, "All", StringComparison.Ordinal);
            string query = _searchText != null ? _searchText.Trim() : string.Empty;
            bool hasQuery = !string.IsNullOrEmpty(query);

            for (int i = 0; i < _allUnits.Count; i++)
            {
                UnitCatalogEntry u = _allUnits[i];

                if (filterByMod && !string.Equals(u.ModName, selectedModKey, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (filterByCategory && !MatchesCategory(u.Category, _selectedCategory))
                    continue;

                if (hasQuery)
                {
                    bool match = u.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 u.IniName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 u.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 u.ModName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!match)
                        continue;
                }

                _filteredUnits.Add(u);
            }

            int maxPage = Mathf.Max(0, (_filteredUnits.Count - 1) / PageSize);
            if (_currentPage > maxPage)
                _currentPage = maxPage;
        }

        private static bool MatchesCategory(string unitCategory, string filterCategory)
        {
            if (string.Equals(filterCategory, "Aircraft", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(unitCategory, "Aircraft", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(unitCategory, "VTOL", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(unitCategory, "STOL", StringComparison.OrdinalIgnoreCase);
            }
            if (string.Equals(filterCategory, "LandUnit", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(unitCategory, "LandUnit", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(unitCategory, "Land", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(unitCategory, "Airfield", StringComparison.OrdinalIgnoreCase);
            }
            return string.Equals(unitCategory, filterCategory, StringComparison.OrdinalIgnoreCase);
        }

        private void OnGUI()
        {
            if (!_visible)
            {
                IsOpen = false;
                IsDragging = false;
                return;
            }

            IsOpen = true;
            GUI.depth = -1000;
            EnsureStyles();

            // Clamp window inside current screen bounds.
            _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, Screen.width - _windowRect.width));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, Screen.height - _windowRect.height));

            HandleWindowDrag();
            WindowRect = _windowRect;

            // Draw crisp solid background, 1px border, and header fill.
            GUI.DrawTexture(new Rect(_windowRect.x - 1f, _windowRect.y - 1f, _windowRect.width + 2f, _windowRect.height + 2f), _texBorder);
            GUI.DrawTexture(_windowRect, _texBgDark);
            GUI.DrawTexture(new Rect(_windowRect.x, _windowRect.y, _windowRect.width, 30f), _texHeader);

            GUILayout.BeginArea(_windowRect);
            DrawContents();
            GUILayout.EndArea();

            DrawHoverTooltip();

            // Swallow stray pointer/scroll events over the window so Noesis/camera below never sees them.
            Event ev = Event.current;
            if (ev != null && _windowRect.Contains(ev.mousePosition))
            {
                if (ev.isMouse || ev.type == EventType.ScrollWheel)
                    ev.Use();
            }
        }

        private void HandleWindowDrag()
        {
            Event ev = Event.current;
            if (ev == null) return;

            // Drag handle excludes the right-side Refresh / Close buttons.
            var dragRect = new Rect(_windowRect.x, _windowRect.y, _windowRect.width - 115f, 30f);

            if (ev.type == EventType.MouseDown && ev.button == 0 && dragRect.Contains(ev.mousePosition))
            {
                _dragOffset = ev.mousePosition - new Vector2(_windowRect.x, _windowRect.y);
                IsDragging = true;
                ev.Use();
            }
            else if (IsDragging && ev.type == EventType.MouseDrag)
            {
                Vector2 next = ev.mousePosition - _dragOffset;
                _windowRect.x = Mathf.Clamp(next.x, 0f, Mathf.Max(0f, Screen.width - _windowRect.width));
                _windowRect.y = Mathf.Clamp(next.y, 0f, Mathf.Max(0f, Screen.height - _windowRect.height));
                ev.Use();
            }
            else if (IsDragging && (ev.type == EventType.MouseUp || ev.rawType == EventType.MouseUp || !Input.GetMouseButton(0)))
            {
                IsDragging = false;
                if (ev.type == EventType.MouseUp)
                    ev.Use();
            }
        }

        private void CheckHoverTooltip(string title, string body)
        {
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                Rect last = GUILayoutUtility.GetLastRect();
                if (last.Contains(Event.current.mousePosition))
                {
                    _hoverTooltipTitle = title;
                    _hoverTooltipBody = body;
                }
            }
        }

        private void DrawHoverTooltip()
        {
            if (string.IsNullOrEmpty(_hoverTooltipBody) ||
                Event.current == null ||
                Event.current.type != EventType.Repaint)
            {
                return;
            }

            const float boxWidth = 340f;
            const float pad = 8f;
            float innerWidth = boxWidth - pad * 2f;

            float titleH = string.IsNullOrEmpty(_hoverTooltipTitle)
                ? 0f
                : _tooltipTitleStyle.CalcHeight(new GUIContent(_hoverTooltipTitle), innerWidth) + 4f;
            float bodyH = _tooltipBodyStyle.CalcHeight(new GUIContent(_hoverTooltipBody), innerWidth);
            float boxHeight = pad * 2f + titleH + bodyH;

            Vector2 mouse = Event.current.mousePosition;
            float x = mouse.x + 14f;
            float y = mouse.y + 22f;

            if (x + boxWidth > _windowRect.xMax - 6f)
                x = Mathf.Max(_windowRect.x + 6f, mouse.x - boxWidth - 10f);
            if (y + boxHeight > _windowRect.yMax - 6f)
                y = Mathf.Max(_windowRect.y + 6f, mouse.y - boxHeight - 8f);

            var rect = new Rect(x, y, boxWidth, boxHeight);
            GUI.DrawTexture(new Rect(rect.x - 1f, rect.y - 1f, rect.width + 2f, rect.height + 2f), _texBorder);
            GUI.DrawTexture(rect, _texTooltipBg);

            float curY = rect.y + pad;
            if (!string.IsNullOrEmpty(_hoverTooltipTitle))
            {
                GUI.Label(new Rect(rect.x + pad, curY, innerWidth, titleH), _hoverTooltipTitle, _tooltipTitleStyle);
                curY += titleH;
            }
            GUI.Label(new Rect(rect.x + pad, curY, innerWidth, bodyH), _hoverTooltipBody, _tooltipBodyStyle);
        }

        private void DrawContents()
        {
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                _hoverTooltipTitle = null;
                _hoverTooltipBody = null;
            }

            GUILayout.BeginVertical();

            // Header bar (30 px).
            GUILayout.BeginHorizontal(GUILayout.Height(30f));
            GUILayout.Space(10f);
            GUILayout.Label("Profile & Plan Generator (Ctrl+Shift+P)", _titleStyle, GUILayout.Height(30f));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Refresh", _btnNormalStyle, GUILayout.Width(68f), GUILayout.Height(24f)))
            {
                BuildUnitCatalog();
            }
            GUILayout.Space(4f);
            if (GUILayout.Button("X", _btnNormalStyle, GUILayout.Width(28f), GUILayout.Height(24f)))
            {
                _visible = false;
                IsOpen = false;
                IsDragging = false;
                GUIUtility.keyboardControl = 0;
            }
            GUILayout.Space(6f);
            GUILayout.EndHorizontal();

            // Controls padded content area.
            GUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(10, 10, 6, 8) });

            // Row 1: Selected object capture + Explicit [ON]/[OFF] option buttons.
            GUILayout.BeginHorizontal();
            GUILayout.Label("Selected:", _labelStyle, GUILayout.Width(64f), GUILayout.Height(24f));
            if (GUILayout.Button("Profile", _btnNormalStyle, GUILayout.Width(60f), GUILayout.Height(24f)))
                CaptureSelected("profiles");
            CheckHoverTooltip(
                "Capture Selected Profile",
                "Renders a 1024 px side-view profile PNG of the unit currently selected in the 3D scene.");

            if (GUILayout.Button("Plan", _btnNormalStyle, GUILayout.Width(50f), GUILayout.Height(24f)))
                CaptureSelected("plans");
            CheckHoverTooltip(
                "Capture Selected Plan",
                "Renders a 1024 px top-down plan PNG of the unit currently selected in the 3D scene.");

            GUILayout.Space(8f);

            string lightingText = ProfileCaptureHelper.UseStudioLighting
                ? "Studio Lighting: [ON]"
                : "Studio Lighting: [OFF]";
            if (GUILayout.Button(
                lightingText,
                ProfileCaptureHelper.UseStudioLighting ? _btnToggleOnStyle : _btnToggleOffStyle,
                GUILayout.Width(160f),
                GUILayout.Height(24f)))
            {
                ProfileCaptureHelper.UseStudioLighting = !ProfileCaptureHelper.UseStudioLighting;
                ProfileCaptureHelper.LastStatusMessage =
                    $"Consistent Studio Lighting {(ProfileCaptureHelper.UseStudioLighting ? "enabled" : "disabled")}.";
            }
            CheckHoverTooltip(
                "Consistent Studio Lighting",
                "Replaces the mission's sun, fog, shadows, and sky reflections with a standardized shadowless studio light rig so every image has uniform brightness regardless of time of day or weather.");

            GUILayout.Space(4f);

            string copyText = ProfileCaptureHelper.AlsoCopyToModFolder
                ? "Copy PNG to Local Mod: [ON]"
                : "Copy PNG to Local Mod: [OFF]";
            if (GUILayout.Button(
                copyText,
                ProfileCaptureHelper.AlsoCopyToModFolder ? _btnToggleOnStyle : _btnToggleOffStyle,
                GUILayout.Width(196f),
                GUILayout.Height(24f)))
            {
                ProfileCaptureHelper.AlsoCopyToModFolder = !ProfileCaptureHelper.AlsoCopyToModFolder;
                ProfileCaptureHelper.LastStatusMessage =
                    $"Copy PNG into Local Mod folder {(ProfileCaptureHelper.AlsoCopyToModFolder ? "enabled" : "disabled")}.";
            }
            CheckHoverTooltip(
                "Copy PNG to Local Mod",
                "Also copies each generated PNG directly into the unit's [Local] mod ui/profiles or ui/plans folder. Disabled automatically for [Base], [Workshop], and [User] entries.");

            GUILayout.Space(4f);

            string tightText = ProfileCaptureHelper.UseTightFraming
                ? "Tight Frame: [ON]"
                : "Tight Frame: [OFF]";
            if (GUILayout.Button(
                tightText,
                ProfileCaptureHelper.UseTightFraming ? _btnToggleOnStyle : _btnToggleOffStyle,
                GUILayout.Width(136f),
                GUILayout.Height(24f)))
            {
                ProfileCaptureHelper.UseTightFraming = !ProfileCaptureHelper.UseTightFraming;
                ProfileCaptureHelper.LastStatusMessage =
                    $"Two-Pass Tight Framing {(ProfileCaptureHelper.UseTightFraming ? "enabled" : "disabled")}.";
            }
            CheckHoverTooltip(
                "Two-Pass Tight Framing",
                "Uses a fast scout render to measure exact non-transparent pixels and reframes the 1024 px camera with a tiny safety margin so rotated meshes leave no wasted empty margins and nothing gets clipped.");

            GUILayout.Space(4f);

            string normalsText = ProfileCaptureHelper.FixMeshNormals
                ? "Fix Normals: [ON]"
                : "Fix Normals: [OFF]";
            if (GUILayout.Button(
                normalsText,
                ProfileCaptureHelper.FixMeshNormals ? _btnToggleOnStyle : _btnToggleOffStyle,
                GUILayout.Width(136f),
                GUILayout.Height(24f)))
            {
                ProfileCaptureHelper.FixMeshNormals = !ProfileCaptureHelper.FixMeshNormals;
                ProfileCaptureHelper.LastStatusMessage =
                    $"Hard-Edge Normal Recalculation {(ProfileCaptureHelper.FixMeshNormals ? "enabled" : "disabled")}.";
            }
            CheckHoverTooltip(
                "Fix Mesh Normals (Experimental)",
                "Splits vertices at sharp edges and recalculates angle-weighted normals in memory before rendering. Useful for mod models with diagonal shading bands across flat hulls/cutouts; originals are restored afterward.");

            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            // Row 2: Studio Lighting & Normal Smoothing parameters when active.
            if (ProfileCaptureHelper.UseStudioLighting || ProfileCaptureHelper.FixMeshNormals)
            {
                GUILayout.Space(4f);
                GUILayout.BeginHorizontal(_rowBoxStyle);
                if (ProfileCaptureHelper.UseStudioLighting)
                {
                    const string elevTitle = "Sun Elevation";
                    const string elevBody = "Vertical pitch angle (degrees above the horizon) of the key studio light for side profile captures.";
                    GUILayout.Label($"Sun Elev: {ProfileCaptureHelper.SunElevation:F0} deg", _mutedStyle, GUILayout.Width(104f), GUILayout.Height(20f));
                    CheckHoverTooltip(elevTitle, elevBody);
                    ProfileCaptureHelper.SunElevation = GUILayout.HorizontalSlider(ProfileCaptureHelper.SunElevation, 5f, 85f, GUILayout.Width(86f));
                    CheckHoverTooltip(elevTitle, elevBody);

                    GUILayout.Space(8f);

                    const string azimTitle = "Sun Azimuth";
                    const string azimBody = "Horizontal angle of the key studio light (-90 deg shines straight from the side profile camera; -110 deg illuminates slightly from the bow).";
                    GUILayout.Label($"Azimuth: {ProfileCaptureHelper.SunAzimuth:F0} deg", _mutedStyle, GUILayout.Width(96f), GUILayout.Height(20f));
                    CheckHoverTooltip(azimTitle, azimBody);
                    ProfileCaptureHelper.SunAzimuth = GUILayout.HorizontalSlider(ProfileCaptureHelper.SunAzimuth, -180f, 180f, GUILayout.Width(86f));
                    CheckHoverTooltip(azimTitle, azimBody);

                    GUILayout.Space(8f);

                    const string intTitle = "Sun Intensity";
                    const string intBody = "Overall brightness multiplier for the studio key and fill directional lights.";
                    GUILayout.Label($"Intensity: {ProfileCaptureHelper.SunIntensity:F2}", _mutedStyle, GUILayout.Width(88f), GUILayout.Height(20f));
                    CheckHoverTooltip(intTitle, intBody);
                    ProfileCaptureHelper.SunIntensity = GUILayout.HorizontalSlider(ProfileCaptureHelper.SunIntensity, 0.2f, 2.5f, GUILayout.Width(76f));
                    CheckHoverTooltip(intTitle, intBody);
                }

                if (ProfileCaptureHelper.FixMeshNormals)
                {
                    if (ProfileCaptureHelper.UseStudioLighting)
                        GUILayout.Space(10f);
                    const string angleTitle = "Smooth Angle Threshold";
                    const string angleBody = "Edges sharper than this angle (in degrees) are treated as hard creases while gentler curves stay smooth. Lower values flatten more faces; higher values keep hulls smoother.";
                    GUILayout.Label($"Smooth Angle: {ProfileCaptureHelper.NormalSmoothAngle:F0} deg", _mutedStyle, GUILayout.Width(118f), GUILayout.Height(20f));
                    CheckHoverTooltip(angleTitle, angleBody);
                    ProfileCaptureHelper.NormalSmoothAngle = Mathf.Round(GUILayout.HorizontalSlider(ProfileCaptureHelper.NormalSmoothAngle, 1f, 85f, GUILayout.Width(76f)));
                    CheckHoverTooltip(angleTitle, angleBody);
                }

                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Reset", _btnNormalStyle, GUILayout.Width(52f), GUILayout.Height(20f)))
                {
                    ProfileCaptureHelper.SunElevation = 22f;
                    ProfileCaptureHelper.SunAzimuth = -110f;
                    ProfileCaptureHelper.SunIntensity = 0.85f;
                    ProfileCaptureHelper.NormalSmoothAngle = 60f;
                }
                CheckHoverTooltip(
                    "Reset Studio Parameters",
                    "Restores default studio lighting and normal smoothing values (Elev 22 deg, Azimuth -110 deg, Intensity 0.85, Smooth Angle 60 deg).");
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(6f);

            // Two-column main area: Left Mod Sidebar (265 px) + Right Unit Browser.
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));

            // LEFT COLUMN: Mod Filter Sidebar
            GUILayout.BeginVertical(GUILayout.Width(265f), GUILayout.ExpandHeight(true));
            GUILayout.Label("Mod / Source Filter", _sectionStyle, GUILayout.Height(20f));
            _modScroll = GUILayout.BeginScrollView(_modScroll, false, true, GUILayout.Width(265f), GUILayout.ExpandHeight(true));
            for (int i = 0; i < _modOptions.Count; i++)
            {
                ModFilterOption opt = _modOptions[i];
                bool selected = (i == _selectedModIndex);
                string label = selected ? $"> {opt.Label}" : opt.Label;
                if (GUILayout.Button(label, selected ? _btnActiveStyle : _btnNormalStyle, GUILayout.Height(24f)))
                {
                    _selectedModIndex = i;
                    _currentPage = 0;
                    _unitScroll.y = 0f;
                    ApplyFilters();
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(10f);

            // RIGHT COLUMN: Search, Category Filters, Batch Actions, Unit List
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

            // Search bar
            GUILayout.BeginHorizontal();
            GUILayout.Label("Search:", _labelStyle, GUILayout.Width(52f), GUILayout.Height(22f));
            string nextSearch = GUILayout.TextField(_searchText, GUILayout.ExpandWidth(true), GUILayout.Height(22f));
            if (!string.Equals(nextSearch, _searchText, StringComparison.Ordinal))
            {
                _searchText = nextSearch;
                _currentPage = 0;
                _unitScroll.y = 0f;
                ApplyFilters();
            }
            if (!string.IsNullOrEmpty(_searchText))
            {
                if (GUILayout.Button("Clear", _btnNormalStyle, GUILayout.Width(52f), GUILayout.Height(22f)))
                {
                    _searchText = string.Empty;
                    _currentPage = 0;
                    _unitScroll.y = 0f;
                    ApplyFilters();
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Category Filter Chips
            GUILayout.BeginHorizontal();
            GUILayout.Label("Type:", _mutedStyle, GUILayout.Width(40f), GUILayout.Height(22f));
            foreach (string cat in new[] { "All", "Vessel", "Aircraft", "Helicopter", "Submarine", "LandUnit" })
            {
                bool isCat = string.Equals(_selectedCategory, cat, StringComparison.Ordinal);
                if (GUILayout.Button(cat, isCat ? _btnActiveStyle : _btnNormalStyle, GUILayout.Height(22f)))
                {
                    _selectedCategory = cat;
                    _currentPage = 0;
                    _unitScroll.y = 0f;
                    ApplyFilters();
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Batch Bar
            GUILayout.BeginHorizontal(_rowBoxStyle);
            if (_batchCoroutine == null)
            {
                GUILayout.Label($"Batch ({_filteredUnits.Count} shown):", _labelStyle, GUILayout.Height(24f));
                GUILayout.FlexibleSpace();
                GUI.enabled = _filteredUnits.Count > 0;
                if (GUILayout.Button("All Profiles", _btnNormalStyle, GUILayout.Width(90f), GUILayout.Height(24f)))
                    StartBatch(true, false);
                CheckHoverTooltip(
                    "Batch Capture All Profiles",
                    "Spawns each unit currently shown in the filtered list one frame at a time, renders its 1024 px profile PNG, and removes the temporary unit.");

                if (GUILayout.Button("All Plans", _btnNormalStyle, GUILayout.Width(80f), GUILayout.Height(24f)))
                    StartBatch(false, true);
                CheckHoverTooltip(
                    "Batch Capture All Plans",
                    "Spawns each unit currently shown in the filtered list one frame at a time, renders its 1024 px top-down plan PNG, and removes the temporary unit.");

                if (GUILayout.Button("Profiles + Plans", _btnNormalStyle, GUILayout.Width(112f), GUILayout.Height(24f)))
                    StartBatch(true, true);
                CheckHoverTooltip(
                    "Batch Capture Profiles + Plans",
                    "Captures both side profile and top-down plan PNGs for every unit currently shown in the filtered list.");
                GUI.enabled = true;
            }
            else
            {
                GUILayout.Label($"Batch {_batchCurrent}/{_batchTotal}: {_batchCurrentLabel}", _labelStyle, GUILayout.Height(24f));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Stop Batch", _btnToggleOffStyle, GUILayout.Width(96f), GUILayout.Height(24f)))
                {
                    _batchStopRequested = true;
                    ProfileCaptureHelper.LastStatusMessage = "Stopping batch after current unit...";
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            // Capture Failure Report panel when errors occurred
            if (_showFailureReport && _recentFailures.Count > 0)
            {
                DrawFailureReportPanel();
                GUILayout.Space(4f);
            }

            // Unit List (paginated at PageSize for smooth IMGUI framerate on 1000+ units)
            int totalCount = _filteredUnits.Count;
            int totalPages = Mathf.Max(1, (totalCount + PageSize - 1) / PageSize);
            int startIdx = _currentPage * PageSize;
            int endIdx = Mathf.Min(totalCount, startIdx + PageSize);

            if (totalCount > PageSize)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Showing {startIdx + 1}-{endIdx} of {totalCount}", _mutedStyle, GUILayout.Height(20f));
                GUILayout.FlexibleSpace();
                GUI.enabled = _currentPage > 0;
                if (GUILayout.Button("< Prev", _btnNormalStyle, GUILayout.Width(58f), GUILayout.Height(20f)))
                {
                    _currentPage--;
                    _unitScroll.y = 0f;
                }
                GUI.enabled = true;
                GUILayout.Label($"Page {_currentPage + 1}/{totalPages}", _mutedStyle, GUILayout.Width(74f), GUILayout.Height(20f));
                GUI.enabled = _currentPage < totalPages - 1;
                if (GUILayout.Button("Next >", _btnNormalStyle, GUILayout.Width(58f), GUILayout.Height(20f)))
                {
                    _currentPage++;
                    _unitScroll.y = 0f;
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            _unitScroll = GUILayout.BeginScrollView(_unitScroll, false, true, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (totalCount == 0)
            {
                GUILayout.Label("No matching units found. Try 'Refresh' or select 'All Mods'.", _mutedStyle);
            }
            else
            {
                for (int i = startIdx; i < endIdx; i++)
                {
                    UnitCatalogEntry u = _filteredUnits[i];
                    GUILayout.BeginHorizontal(_rowBoxStyle);

                    GUILayout.BeginVertical();
                    GUILayout.Label($"{u.DisplayName}  [{u.IniName}]", _labelStyle, GUILayout.Height(18f));
                    GUILayout.Label($"{u.Category}  |  {u.ModName} {u.SourceKindTag}", _mutedStyle, GUILayout.Height(15f));
                    if (_unitErrorByIni.TryGetValue(u.IniName, out string unitErr))
                        GUILayout.Label($"FAILED: {unitErr}", _errorItemStyle);
                    GUILayout.EndVertical();

                    GUILayout.FlexibleSpace();

                    GUILayout.BeginVertical();
                    GUILayout.Space(4f);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Profile", _btnNormalStyle, GUILayout.Width(60f), GUILayout.Height(24f)))
                        RunSingleUnitCapture(u, "profiles");

                    if (GUILayout.Button("Plan", _btnNormalStyle, GUILayout.Width(50f), GUILayout.Height(24f)))
                        RunSingleUnitCapture(u, "plans");
                    GUILayout.EndHorizontal();
                    GUILayout.EndVertical();

                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();

            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            // Status bar footer
            GUILayout.Space(4f);
            if (ProfileCaptureHelper.LastStatusIsError)
            {
                GUILayout.BeginHorizontal(_errorBoxStyle);
                GUILayout.Label($"ERROR: {ProfileCaptureHelper.LastStatusMessage}", _statusErrorStyle);
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label(ProfileCaptureHelper.LastStatusMessage, _statusStyle, GUILayout.Height(18f));
            }

            GUILayout.EndVertical();
            GUILayout.EndVertical();
        }

        private void DrawFailureReportPanel()
        {
            GUILayout.BeginVertical(_errorBoxStyle);

            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                Rect r = GUILayoutUtility.GetLastRect();
                // Top and bottom red border highlights for quick visual scanning.
                GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1f), _texErrorBorder);
                GUI.DrawTexture(new Rect(r.x, r.yMax - 1f, r.width, 1f), _texErrorBorder);
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Capture Failures ({_recentFailures.Count}) - What Failed & Why:", _errorTitleStyle, GUILayout.Height(22f));
            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Copy Report", _btnNormalStyle, GUILayout.Width(88f), GUILayout.Height(22f)))
            {
                var sb = new StringBuilder();
                for (int i = 0; i < _recentFailures.Count; i++)
                {
                    FailureRecord f = _recentFailures[i];
                    sb.AppendLine($"[{f.Folder.ToUpperInvariant()}] {f.DisplayName} [{f.IniName}]: {f.Reason}");
                }
                GUIUtility.systemCopyBuffer = sb.ToString();
                ProfileCaptureHelper.LastStatusMessage = $"Copied {_recentFailures.Count} failure detail(s) to clipboard.";
                ProfileCaptureHelper.LastStatusIsError = false;
            }

            bool hasRetryable = false;
            for (int i = 0; i < _recentFailures.Count; i++)
            {
                if (!string.IsNullOrEmpty(_recentFailures[i].IniName))
                {
                    hasRetryable = true;
                    break;
                }
            }

            GUI.enabled = (_batchCoroutine == null && hasRetryable);
            if (GUILayout.Button("Retry Failed", _btnNormalStyle, GUILayout.Width(86f), GUILayout.Height(22f)))
                RetryFailedCaptures();
            GUI.enabled = true;

            if (GUILayout.Button("Dismiss", _btnToggleOffStyle, GUILayout.Width(64f), GUILayout.Height(22f)))
            {
                _showFailureReport = false;
                _recentFailures.Clear();
            }
            GUILayout.EndHorizontal();

            float scrollHeight = Mathf.Min(130f, 12f + _recentFailures.Count * 36f);
            _failureScroll = GUILayout.BeginScrollView(_failureScroll, false, true, GUILayout.Height(scrollHeight));
            for (int i = 0; i < _recentFailures.Count; i++)
            {
                FailureRecord f = _recentFailures[i];
                string folderTag = string.IsNullOrEmpty(f.Folder) ? "CAPTURE" : f.Folder.ToUpperInvariant();
                string iniTag = string.IsNullOrEmpty(f.IniName) ? string.Empty : $" [{f.IniName}]";
                GUILayout.Label($"- [{folderTag}] {f.DisplayName}{iniTag}\n  Why: {f.Reason}", _errorItemStyle);
            }
            GUILayout.EndScrollView();

            GUILayout.EndVertical();
        }

        private void RecordFailure(UnitCatalogEntry unit, string displayName, string iniName, string folder, string reason, bool isBatch)
        {
            string safeReason = string.IsNullOrWhiteSpace(reason) ? "Unknown error (see Player.log)." : reason;
            bool isPlan = string.Equals(folder, "plans", StringComparison.OrdinalIgnoreCase);

            if (!isBatch)
            {
                _recentFailures.Clear();
            }

            _recentFailures.Add(new FailureRecord
            {
                Unit = unit,
                DisplayName = string.IsNullOrEmpty(displayName) ? (string.IsNullOrEmpty(iniName) ? "Selected Unit" : iniName) : displayName,
                IniName = iniName ?? string.Empty,
                Folder = folder ?? string.Empty,
                Reason = safeReason,
                CaptureProfile = !isPlan,
                CapturePlan = isPlan
            });

            if (!string.IsNullOrEmpty(iniName))
            {
                _unitErrorByIni[iniName] = $"[{folder}] {safeReason}";
            }

            _showFailureReport = true;
            _failureScroll.y = 0f;
        }

        private void RunSingleUnitCapture(UnitCatalogEntry u, string folder)
        {
            if (u == null) return;

            bool ok = ProfileCaptureHelper.CaptureSingleIni(u.IniName, folder, u.ModRootPath);
            if (ok)
            {
                _unitErrorByIni.Remove(u.IniName);
            }
            else
            {
                RecordFailure(u, u.DisplayName, u.IniName, folder, ProfileCaptureHelper.LastFailureReason, false);
            }
        }

        private void CaptureSelected(string folder)
        {
            if (!Singleton<RenderPosition>.InstanceExists(false))
            {
                const string msg = "Load into any mission or 3D scene first.";
                ProfileCaptureHelper.SetError(msg);
                RecordFailure(null, "Selected Unit", string.Empty, folder, msg, false);
                return;
            }

            ObjectBase selected = Singleton<RenderPosition>.Instance.SelectedObject;
            if (selected == null)
            {
                const string msg = "No unit currently selected in the 3D scene.";
                ProfileCaptureHelper.SetError(msg);
                RecordFailure(null, "Selected Unit", string.Empty, folder, msg, false);
                return;
            }

            string iniName = string.Empty;
            try
            {
                iniName = selected.getObjectIniName();
            }
            catch
            {
                iniName = selected.name;
            }

            bool isPlan = string.Equals(folder, "plans", StringComparison.OrdinalIgnoreCase);
            Vector3 camPos = isPlan ? new Vector3(0f, 1f, 0f) : new Vector3(1f, 0f, 0f);
            Vector3 lookVec = isPlan ? new Vector3(90f, 0f, 0f) : new Vector3(0f, -90f, 0f);

            bool ok = ProfileCaptureHelper.CaptureObjectProfile(folder, selected, camPos, lookVec);
            if (ok)
            {
                if (!string.IsNullOrEmpty(iniName))
                    _unitErrorByIni.Remove(iniName);
            }
            else
            {
                UnitCatalogEntry matched = null;
                if (!string.IsNullOrEmpty(iniName))
                {
                    for (int i = 0; i < _allUnits.Count; i++)
                    {
                        if (string.Equals(_allUnits[i].IniName, iniName, StringComparison.OrdinalIgnoreCase))
                        {
                            matched = _allUnits[i];
                            break;
                        }
                    }
                }
                RecordFailure(matched, matched != null ? matched.DisplayName : selected.name, iniName, folder, ProfileCaptureHelper.LastFailureReason, false);
            }
        }

        private void StartBatch(bool captureProfiles, bool capturePlans)
        {
            if (_batchCoroutine != null || _filteredUnits.Count == 0)
                return;

            if (!Singleton<ObjectsManager>.InstanceExists(false))
            {
                const string msg = "Load into any mission or 3D scene before batch capturing.";
                ProfileCaptureHelper.SetError(msg);
                RecordFailure(null, "Batch Capture", string.Empty, capturePlans && !captureProfiles ? "plans" : "profiles", msg, false);
                return;
            }

            var queue = new List<BatchWorkItem>(_filteredUnits.Count);
            for (int i = 0; i < _filteredUnits.Count; i++)
            {
                queue.Add(new BatchWorkItem
                {
                    Unit = _filteredUnits[i],
                    CaptureProfile = captureProfiles,
                    CapturePlan = capturePlans
                });
            }

            LaunchBatchQueue(queue);
        }

        private void RetryFailedCaptures()
        {
            if (_batchCoroutine != null || _recentFailures.Count == 0)
                return;

            if (!Singleton<ObjectsManager>.InstanceExists(false))
            {
                const string msg = "Load into any mission or 3D scene before retrying captures.";
                ProfileCaptureHelper.SetError(msg);
                return;
            }

            var byIni = new Dictionary<string, BatchWorkItem>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();

            for (int i = 0; i < _recentFailures.Count; i++)
            {
                FailureRecord f = _recentFailures[i];
                if (string.IsNullOrEmpty(f.IniName))
                    continue;

                UnitCatalogEntry entry = f.Unit;
                if (entry == null)
                {
                    for (int j = 0; j < _allUnits.Count; j++)
                    {
                        if (string.Equals(_allUnits[j].IniName, f.IniName, StringComparison.OrdinalIgnoreCase))
                        {
                            entry = _allUnits[j];
                            break;
                        }
                    }
                }

                if (entry == null)
                {
                    entry = new UnitCatalogEntry
                    {
                        IniName = f.IniName,
                        DisplayName = string.IsNullOrEmpty(f.DisplayName) ? f.IniName : f.DisplayName,
                        ModRootPath = ProfileCaptureHelper.ResolveLocalModRootForIni(f.IniName)
                    };
                }

                if (byIni.TryGetValue(f.IniName, out BatchWorkItem existing))
                {
                    existing.CaptureProfile |= f.CaptureProfile;
                    existing.CapturePlan |= f.CapturePlan;
                    byIni[f.IniName] = existing;
                }
                else
                {
                    byIni[f.IniName] = new BatchWorkItem
                    {
                        Unit = entry,
                        CaptureProfile = f.CaptureProfile,
                        CapturePlan = f.CapturePlan
                    };
                    order.Add(f.IniName);
                }
            }

            if (order.Count == 0)
                return;

            var queue = new List<BatchWorkItem>(order.Count);
            for (int i = 0; i < order.Count; i++)
                queue.Add(byIni[order[i]]);

            LaunchBatchQueue(queue);
        }

        private void LaunchBatchQueue(List<BatchWorkItem> queue)
        {
            _recentFailures.Clear();
            _showFailureReport = false;
            _batchStopRequested = false;
            _batchCurrent = 0;
            _batchTotal = queue.Count;
            _batchCoroutine = StartCoroutine(RunBatchCoroutine(queue));
        }

        private IEnumerator RunBatchCoroutine(List<BatchWorkItem> queue)
        {
            int okCount = 0;
            int failCount = 0;

            for (int i = 0; i < queue.Count; i++)
            {
                if (_batchStopRequested)
                    break;

                BatchWorkItem item = queue[i];
                UnitCatalogEntry u = item.Unit;
                _batchCurrent = i + 1;
                _batchCurrentLabel = $"{u.DisplayName} ({u.IniName})";

                bool unitOk = true;
                string firstUnitError = null;

                if (item.CaptureProfile)
                {
                    if (!ProfileCaptureHelper.CaptureSingleIni(u.IniName, "profiles", u.ModRootPath))
                    {
                        unitOk = false;
                        string err = ProfileCaptureHelper.LastFailureReason;
                        firstUnitError = $"[profiles] {err}";
                        RecordFailure(u, u.DisplayName, u.IniName, "profiles", err, true);
                    }
                }
                if (item.CapturePlan && !_batchStopRequested)
                {
                    if (!ProfileCaptureHelper.CaptureSingleIni(u.IniName, "plans", u.ModRootPath))
                    {
                        unitOk = false;
                        string err = ProfileCaptureHelper.LastFailureReason;
                        if (firstUnitError == null)
                            firstUnitError = $"[plans] {err}";
                        RecordFailure(u, u.DisplayName, u.IniName, "plans", err, true);
                    }
                }

                if (unitOk)
                {
                    okCount++;
                    _unitErrorByIni.Remove(u.IniName);
                }
                else
                {
                    failCount++;
                    if (!string.IsNullOrEmpty(firstUnitError))
                        _unitErrorByIni[u.IniName] = firstUnitError;
                }

                yield return null;
            }

            string prefix = _batchStopRequested ? "Batch stopped" : "Batch complete";
            if (_recentFailures.Count > 0)
            {
                _showFailureReport = true;
                ProfileCaptureHelper.SetError(
                    $"{prefix}: {okCount} succeeded, {failCount} unit(s) failed ({_recentFailures.Count} error(s) - see Failure Report above).");
            }
            else
            {
                ProfileCaptureHelper.SetSuccess($"{prefix}: all {okCount} unit(s) succeeded with 0 errors.");
            }

            _batchCurrentLabel = string.Empty;
            _batchCoroutine = null;
            _batchStopRequested = false;
        }
    }
}
