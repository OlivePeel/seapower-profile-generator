using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using SeaPower;
using SeapowerUI;
using UnityEngine;
using UnityEngine.Rendering;

namespace SeaPowerProfileGenerator
{
    internal static class ProfileCaptureHelper
    {
        private const int TargetWidth = 1024;

        public static bool UseStudioLighting = true;
        public static float SunElevation = 22f;
        public static float SunAzimuth = -110f;
        public static float SunIntensity = 0.85f;
        public static bool AlsoCopyToModFolder = false;
        public static bool UseTightFraming = true;
        public static bool FixMeshNormals = false;
        public static float NormalSmoothAngle = 60f;
        public static string LastStatusMessage = "Ready. Press Ctrl+Shift+P to toggle window.";
        public static bool LastStatusIsError = false;
        public static string LastFailureReason = string.Empty;

        public static bool SetError(string reason)
        {
            LastStatusMessage = reason;
            LastFailureReason = reason;
            LastStatusIsError = true;
            return false;
        }

        public static void SetSuccess(string message)
        {
            LastStatusMessage = message;
            LastFailureReason = string.Empty;
            LastStatusIsError = false;
        }

        private static readonly FieldInfo ConsoleExecutedCommandsField = AccessTools.Field(typeof(ConsoleView), "executedCommands");
        private static readonly FieldInfo ConsoleCommandIndexField = AccessTools.Field(typeof(ConsoleView), "commandIndex");
        private static readonly FieldInfo ConsoleListField = AccessTools.Field(typeof(ConsoleView), "ConsoleList");
        private static readonly FieldInfo ConsoleInputBoxField = AccessTools.Field(typeof(ConsoleView), "InputBox");

        private static readonly FieldInfo ObpField = AccessTools.Field(typeof(ObjectBase), "_obp");
        private static readonly FieldInfo VisibleObjectsParentField = AccessTools.Field(typeof(ObjectBaseParameters), "_visibleObjectsParent");
        private static readonly FieldInfo AfterburnerObjectField = AccessTools.Field(typeof(AircraftParameters), "_afterburnerObject");

        private static readonly FieldInfo HeliHfcsField = AccessTools.Field(typeof(Helicopter), "_hfcs");
        private static readonly FieldInfo HfcsRotorModelField = AccessTools.Field(typeof(HelicopterFlightControlSystem), "_rotorModel");
        private static readonly FieldInfo HfcsRotorDiscModelField = AccessTools.Field(typeof(HelicopterFlightControlSystem), "_rotorDiscModel");
        private static readonly FieldInfo HfcsInitialRotationField = AccessTools.Field(typeof(HelicopterFlightControlSystem), "_initialRotation");

        private static readonly FieldInfo RtmRenderTextureField = AccessTools.Field(typeof(RenderTextureManager), "_renderTexture");
        private static readonly FieldInfo RtmCameraField = AccessTools.Field(typeof(RenderTextureManager), "_camera");

        private static readonly FieldInfo OmListOfAllObjectsField = AccessTools.Field(typeof(ObjectsManager), "_listOfAllObjects");
        private static readonly FieldInfo OmListOfAllUnitsField = AccessTools.Field(typeof(ObjectsManager), "_listOfAllUnits");
        private static readonly FieldInfo OmListOfAllVesselObjectsField = AccessTools.Field(typeof(ObjectsManager), "_listOfAllVesselObjects");
        private static readonly FieldInfo OmListOfAllAircraftObjectsField = AccessTools.Field(typeof(ObjectsManager), "_listOfAllAircraftObjects");
        private static readonly FieldInfo OmListOfAllPlayerVesselObjectsField = AccessTools.Field(typeof(ObjectsManager), "_listOfAllPlayerVesselObjects");
        private static readonly FieldInfo OmListOfAllPlayerAircraftObjectsField = AccessTools.Field(typeof(ObjectsManager), "_listOfAllPlayerAircraftObjects");
        private static readonly FieldInfo OmListOfAllNonPlayerObjectsField = AccessTools.Field(typeof(ObjectsManager), "_listOfAllNonPlayerObjects");

        public static void AppendConsoleLine(ConsoleView console, string text)
        {
            if (console == null) return;
            console.LogEntries.Add(text);
            if (ConsoleListField?.GetValue(console) is Noesis.ListView list && console.LogEntries.Count > 0)
                list.ScrollIntoView(console.LogEntries[console.LogEntries.Count - 1]);
            if (ConsoleInputBoxField?.GetValue(console) is Noesis.TextBox inputBox)
                inputBox.Focus();
        }

        public static void RecordExecutedCommand(ConsoleView console, string rawInput)
        {
            if (console == null) return;
            if (ConsoleExecutedCommandsField?.GetValue(console) is List<string> history)
            {
                history.Add(rawInput);
                ConsoleCommandIndexField?.SetValue(console, history.Count);
            }
            console.InputString = string.Empty;
        }

        public static bool IsLocalModDirectory(string modRootPath)
        {
            if (string.IsNullOrWhiteSpace(modRootPath))
                return false;

            try
            {
                string normPath = Path.GetFullPath(modRootPath)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string dirName = Path.GetFileName(normPath);

                if (string.Equals(dirName, "original", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(dirName, "user", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (Singleton<FileManager>.InstanceExists(false) &&
                    Singleton<FileManager>.Instance.Directories != null)
                {
                    foreach (SearchDirectory dir in Singleton<FileManager>.Instance.Directories)
                    {
                        if (dir == null || dir.DirectoryInfo == null)
                            continue;

                        string normDir = Path.GetFullPath(dir.DirectoryInfo.FullName)
                            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                        if (string.Equals(normDir, normPath, StringComparison.OrdinalIgnoreCase))
                            return !dir.IsSteam && dir.Kind != LayerKind.Base && dir.Kind != LayerKind.User;
                    }
                }

                if (normPath.IndexOf("workshop", StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;

                if (!string.IsNullOrEmpty(Application.streamingAssetsPath))
                {
                    string normStreaming = Path.GetFullPath(Application.streamingAssetsPath)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    return normPath.StartsWith(normStreaming + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        public static string ResolveModRootFromUnitFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return null;
            try
            {
                string unitFolder = Path.GetDirectoryName(filePath);
                if (string.IsNullOrEmpty(unitFolder)) return null;
                DirectoryInfo parent = Directory.GetParent(unitFolder);
                if (parent == null) return null;
                return IsLocalModDirectory(parent.FullName) ? parent.FullName : null;
            }
            catch
            {
                return null;
            }
        }

        public static string ResolveLocalModRootForIni(string iniName)
        {
            if (string.IsNullOrWhiteSpace(iniName) || !Singleton<FileManager>.InstanceExists(false))
                return null;

            FileManager fm = Singleton<FileManager>.Instance;
            foreach (string folderName in new[] { "vessels", "aircraft", "land_units" })
            {
                string full = fm.GetFile($"{folderName}/{iniName}.ini", LayerKind.All);
                if (!string.IsNullOrEmpty(full))
                    return ResolveModRootFromUnitFile(full);
            }

            return null;
        }

        public static bool CaptureObjectProfile(
            string folder,
            ObjectBase targetObject,
            Vector3 cameraPosition,
            Vector3 lookVector,
            string modRootPath = null)
        {
            if (targetObject == null)
            {
                Debug.LogWarning("[ProfileGenerator] No target object to capture.");
                return SetError("No target object selected or spawned.");
            }

            GameObject cameraPrefab = Resources.Load<GameObject>("Camera");
            if (cameraPrefab == null)
            {
                Debug.LogError("[ProfileGenerator] Resources.Load<GameObject>(\"Camera\") returned null.");
                return SetError("Could not load Resources 'Camera' prefab.");
            }

            // Save target transform state and isolate high in empty sky to avoid terrain/host occlusion.
            Transform unitTransform = targetObject.transform;
            Transform origParent = unitTransform.parent;
            Vector3 origPos = unitTransform.position;
            Quaternion origRot = unitTransform.rotation;

            // Rotor state backup for helicopters.
            GameObject[] rotorModels = null;
            GameObject[] rotorDiscModels = null;
            bool[] origRotorActive = null;
            Quaternion[] origRotorLocalRot = null;
            bool[] origDiscActive = null;

            // Particles & afterburner state backup.
            GameObject particlesGo = null;
            bool origParticlesGoActive = false;
            ParticleSystem[] particleSystems = null;
            bool[] origPsActive = null;
            GameObject afterburnerGo = null;
            bool origAfterburnerActive = false;

            // Camera object & render texture backup.
            GameObject cameraObj = null;
            RenderTextureManager rtm = null;
            Camera cam = null;
            RenderTexture origCamTarget = null;
            RenderTexture origRtmRt = null;
            RenderTexture customRt = null;

            // Studio lighting state backup.
            bool appliedStudioLighting = false;
            bool origFog = RenderSettings.fog;
            AmbientMode origAmbientMode = RenderSettings.ambientMode;
            Color origAmbientLight = RenderSettings.ambientLight;
            Color origAmbientSky = RenderSettings.ambientSkyColor;
            Color origAmbientEquator = RenderSettings.ambientEquatorColor;
            Color origAmbientGround = RenderSettings.ambientGroundColor;
            float origAmbientIntensity = RenderSettings.ambientIntensity;
            float origReflectionIntensity = RenderSettings.reflectionIntensity;
            List<Light> disabledDirLights = null;
            GameObject studioSunGo = null;
            GameObject studioFillGo = null;
            List<(MeshFilter mf, Mesh origMesh)> modifiedMeshFilters = null;
            List<Mesh> tempMeshes = null;

            try
            {
                unitTransform.SetParent(null, true);
                unitTransform.position = origPos + new Vector3(0f, 5000f, 0f);
                unitTransform.rotation = Quaternion.identity;
                unitTransform.localEulerAngles = Vector3.zero;

                if (UseStudioLighting)
                {
                    appliedStudioLighting = true;
                    disabledDirLights = new List<Light>();
                    Light[] allLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
                    foreach (Light l in allLights)
                    {
                        if (l != null && l.type == LightType.Directional && l.enabled)
                        {
                            disabledDirLights.Add(l);
                            l.enabled = false;
                        }
                    }

                    RenderSettings.fog = false;
                    RenderSettings.reflectionIntensity = 0f;
                    RenderSettings.ambientMode = AmbientMode.Trilight;
                    RenderSettings.ambientSkyColor = new Color(0.76f, 0.79f, 0.83f);
                    RenderSettings.ambientEquatorColor = new Color(0.68f, 0.71f, 0.75f);
                    RenderSettings.ambientGroundColor = new Color(0.56f, 0.59f, 0.63f);
                    RenderSettings.ambientIntensity = 1.0f;

                    bool isPlanView = string.Equals(folder, "plans", StringComparison.OrdinalIgnoreCase);

                    studioSunGo = new GameObject("ProfileGenerator_StudioSun");
                    Light sun = studioSunGo.AddComponent<Light>();
                    sun.type = LightType.Directional;
                    sun.color = new Color(1.0f, 0.98f, 0.95f);
                    sun.intensity = SunIntensity * 0.80f;
                    sun.shadows = LightShadows.None;
                    studioSunGo.transform.rotation = isPlanView
                        ? Quaternion.Euler(75f, -45f, 0f)
                        : Quaternion.Euler(SunElevation, SunAzimuth, 0f);

                    studioFillGo = new GameObject("ProfileGenerator_StudioFill");
                    Light fill = studioFillGo.AddComponent<Light>();
                    fill.type = LightType.Directional;
                    fill.color = new Color(0.95f, 0.97f, 1.0f);
                    fill.intensity = SunIntensity * 0.25f;
                    fill.shadows = LightShadows.None;
                    studioFillGo.transform.rotation = isPlanView
                        ? Quaternion.Euler(85f, 0f, 0f)
                        : Quaternion.Euler(10f, -90f, 0f);
                }

                // Show solid 3D helicopter blades and hide spinning discs without modifying INI files.
                if (targetObject is Helicopter heli)
                {
                    var hfcs = HeliHfcsField?.GetValue(heli) as HelicopterFlightControlSystem;
                    if (hfcs != null)
                    {
                        rotorModels = HfcsRotorModelField?.GetValue(hfcs) as GameObject[];
                        rotorDiscModels = HfcsRotorDiscModelField?.GetValue(hfcs) as GameObject[];
                        var initRots = HfcsInitialRotationField?.GetValue(hfcs) as Quaternion[];

                        if (rotorModels != null)
                        {
                            origRotorActive = new bool[rotorModels.Length];
                            origRotorLocalRot = new Quaternion[rotorModels.Length];
                            for (int i = 0; i < rotorModels.Length; i++)
                            {
                                var rm = rotorModels[i];
                                if (rm == null) continue;
                                origRotorActive[i] = rm.activeSelf;
                                origRotorLocalRot[i] = rm.transform.localRotation;
                                rm.SetActive(true);
                                if (initRots != null && i < initRots.Length)
                                    rm.transform.localRotation = initRots[i];
                            }
                        }

                        if (rotorDiscModels != null)
                        {
                            origDiscActive = new bool[rotorDiscModels.Length];
                            for (int i = 0; i < rotorDiscModels.Length; i++)
                            {
                                var dm = rotorDiscModels[i];
                                if (dm == null) continue;
                                origDiscActive[i] = dm.activeSelf;
                                dm.SetActive(false);
                            }
                        }
                    }
                }

                // Hide particles and afterburner during capture.
                Transform visibleTf = unitTransform.Find("VisibleObjects");
                if (visibleTf != null)
                {
                    Transform pTf = visibleTf.Find("Particles");
                    if (pTf != null)
                    {
                        particlesGo = pTf.gameObject;
                        origParticlesGoActive = particlesGo.activeSelf;
                        particlesGo.SetActive(false);
                    }
                }

                particleSystems = targetObject.GetComponentsInChildren<ParticleSystem>(true);
                if (particleSystems != null && particleSystems.Length > 0)
                {
                    origPsActive = new bool[particleSystems.Length];
                    for (int i = 0; i < particleSystems.Length; i++)
                    {
                        if (particleSystems[i] == null) continue;
                        origPsActive[i] = particleSystems[i].gameObject.activeSelf;
                        particleSystems[i].gameObject.SetActive(false);
                    }
                }

                var obp = ObpField?.GetValue(targetObject) as ObjectBaseParameters;
                if (obp is AircraftParameters ap)
                {
                    afterburnerGo = AfterburnerObjectField?.GetValue(ap) as GameObject;
                    if (afterburnerGo != null)
                    {
                        origAfterburnerActive = afterburnerGo.activeSelf;
                        afterburnerGo.SetActive(false);
                    }
                }

                if (FixMeshNormals)
                {
                    ApplyHardEdgeNormals(targetObject.gameObject, NormalSmoothAngle, out modifiedMeshFilters, out tempMeshes);
                }

                GameObject visibleObjectsParent = obp != null
                    ? VisibleObjectsParentField?.GetValue(obp) as GameObject
                    : null;
                if (visibleObjectsParent == null)
                    visibleObjectsParent = visibleTf != null ? visibleTf.gameObject : targetObject.gameObject;

                Bounds maxBounds = RenderTextureManager.GetMaxBounds(visibleObjectsParent);
                if (maxBounds.size.z <= 0.0001f || maxBounds.size.x <= 0.0001f)
                {
                    string reason = $"Invalid bounds ({maxBounds.size}) for {targetObject.getObjectIniName()}.";
                    Debug.LogError($"[ProfileGenerator] {reason}");
                    return SetError(reason);
                }

                cameraObj = UnityEngine.Object.Instantiate(cameraPrefab);
                if (cameraObj == null)
                {
                    const string reason = "Failed to instantiate Resources 'Camera' prefab.";
                    Debug.LogError($"[ProfileGenerator] {reason}");
                    return SetError(reason);
                }

                cameraObj.SetActive(true);
                Transform camTf = cameraObj.transform;
                camTf.SetParent(visibleObjectsParent.transform, true);
                camTf.position = maxBounds.center + cameraPosition;
                camTf.localEulerAngles = lookVector;

                rtm = cameraObj.GetComponent<RenderTextureManager>();
                if (rtm == null)
                {
                    const string reason = "Instantiated Camera prefab has no RenderTextureManager component.";
                    Debug.LogError($"[ProfileGenerator] {reason}");
                    return SetError(reason);
                }

                cam = RtmCameraField?.GetValue(rtm) as Camera ?? cameraObj.GetComponentInChildren<Camera>(true);
                if (cam == null)
                {
                    const string reason = "Could not resolve RenderTextureManager._camera.";
                    Debug.LogError($"[ProfileGenerator] {reason}");
                    return SetError(reason);
                }

                origCamTarget = cam.targetTexture;
                origRtmRt = RtmRenderTextureField?.GetValue(rtm) as RenderTexture;

                // Force transparent clear color so we never capture Unity's solid #354667 sky/background.
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(194f / 255f, 180f / 255f, 169f / 255f, 0f);

                bool isPlan = string.Equals(folder, "plans", StringComparison.OrdinalIgnoreCase);
                float aspectRatio = isPlan
                    ? (maxBounds.size.z / maxBounds.size.x)
                    : (maxBounds.size.y / maxBounds.size.z);
                int width = TargetWidth;
                int height = Mathf.Max(1, (int)(width * aspectRatio));

                int maxTexSize = SystemInfo.maxTextureSize > 0 ? SystemInfo.maxTextureSize : 16384;
                if (height > maxTexSize)
                {
                    float scale = (float)maxTexSize / height;
                    height = maxTexSize;
                    width = Mathf.Max(1, Mathf.RoundToInt(width * scale));
                }

                float finalOrthoSize = isPlan ? maxBounds.extents.z : maxBounds.extents.y;
                if (UseTightFraming)
                {
                    TryRefineFramingPass(cam, camTf, origRtmRt, ref width, ref height, ref finalOrthoSize, maxTexSize);
                }

                RenderTextureDescriptor desc = origRtmRt != null
                    ? origRtmRt.descriptor
                    : new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24);
                desc.width = width;
                desc.height = height;

                customRt = new RenderTexture(desc);
                RtmRenderTextureField?.SetValue(rtm, customRt);
                cam.targetTexture = customRt;
                cam.orthographicSize = finalOrthoSize;

                // Use the 2-argument SaveTexture overload so no variant suffix is appended.
                string iniName = targetObject.getObjectIniName();
                rtm.SaveTexture(folder, iniName);

                string userPng = Path.Combine(Application.streamingAssetsPath, "user", "ui", folder, iniName + ".png");
                if (!File.Exists(userPng) || new FileInfo(userPng).Length <= 0)
                {
                    Debug.LogError($"[ProfileGenerator] SaveTexture failed to write a valid PNG at '{userPng}'.");
                    return SetError($"SaveTexture failed to write a valid PNG at user/ui/{folder}/{iniName}.png.");
                }

                string savedNote = $"Saved user/ui/{folder}/{iniName}.png ({width}x{height})";

                if (AlsoCopyToModFolder)
                {
                    if (string.IsNullOrEmpty(modRootPath))
                        modRootPath = ResolveLocalModRootForIni(iniName);

                    if (!string.IsNullOrEmpty(modRootPath) && IsLocalModDirectory(modRootPath))
                    {
                        try
                        {
                            string modUiDir = Path.Combine(modRootPath, "ui", folder);
                            Directory.CreateDirectory(modUiDir);
                            string modPng = Path.Combine(modUiDir, iniName + ".png");
                            if (!string.Equals(Path.GetFullPath(userPng), Path.GetFullPath(modPng), StringComparison.OrdinalIgnoreCase))
                            {
                                File.Copy(userPng, modPng, true);
                                savedNote += " + copied to local mod folder";
                            }
                        }
                        catch (Exception copyEx)
                        {
                            Debug.LogWarning($"[ProfileGenerator] Failed copying {iniName}.png to local mod folder '{modRootPath}': {copyEx.Message}");
                            return SetError($"Saved user/ui/{folder}/{iniName}.png, but copying to local mod folder '{modRootPath}' failed: {copyEx.Message}");
                        }
                    }
                    else
                    {
                        savedNote += " (mod copy skipped: not a local mod)";
                    }
                }

                SetSuccess(savedNote);
                Debug.Log($"[ProfileGenerator] {savedNote}");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ProfileGenerator] CaptureObjectProfile failed: {ex}");
                return SetError($"Error capturing {targetObject.getObjectIniName()}: {ex.Message}");
            }
            finally
            {
                if (modifiedMeshFilters != null)
                {
                    for (int i = 0; i < modifiedMeshFilters.Count; i++)
                    {
                        var pair = modifiedMeshFilters[i];
                        if (pair.mf != null)
                            pair.mf.sharedMesh = pair.origMesh;
                    }
                }

                if (tempMeshes != null)
                {
                    for (int i = 0; i < tempMeshes.Count; i++)
                    {
                        if (tempMeshes[i] != null)
                            UnityEngine.Object.DestroyImmediate(tempMeshes[i]);
                    }
                }

                if (studioFillGo != null)
                    UnityEngine.Object.DestroyImmediate(studioFillGo);

                if (studioSunGo != null)
                    UnityEngine.Object.DestroyImmediate(studioSunGo);

                if (appliedStudioLighting)
                {
                    if (disabledDirLights != null)
                    {
                        foreach (Light l in disabledDirLights)
                        {
                            if (l != null)
                                l.enabled = true;
                        }
                    }

                    RenderSettings.fog = origFog;
                    RenderSettings.ambientMode = origAmbientMode;
                    RenderSettings.ambientLight = origAmbientLight;
                    RenderSettings.ambientSkyColor = origAmbientSky;
                    RenderSettings.ambientEquatorColor = origAmbientEquator;
                    RenderSettings.ambientGroundColor = origAmbientGround;
                    RenderSettings.ambientIntensity = origAmbientIntensity;
                    RenderSettings.reflectionIntensity = origReflectionIntensity;
                }

                if (cam != null)
                    cam.targetTexture = origCamTarget;

                if (rtm != null && RtmRenderTextureField != null)
                    RtmRenderTextureField.SetValue(rtm, origRtmRt);

                if (cameraObj != null)
                    UnityEngine.Object.DestroyImmediate(cameraObj);

                if (customRt != null)
                {
                    customRt.Release();
                    UnityEngine.Object.DestroyImmediate(customRt);
                }

                if (rotorModels != null && origRotorActive != null)
                {
                    for (int i = 0; i < rotorModels.Length; i++)
                    {
                        if (rotorModels[i] == null) continue;
                        rotorModels[i].SetActive(origRotorActive[i]);
                        rotorModels[i].transform.localRotation = origRotorLocalRot[i];
                    }
                }

                if (rotorDiscModels != null && origDiscActive != null)
                {
                    for (int i = 0; i < rotorDiscModels.Length; i++)
                    {
                        if (rotorDiscModels[i] == null) continue;
                        rotorDiscModels[i].SetActive(origDiscActive[i]);
                    }
                }

                if (afterburnerGo != null)
                    afterburnerGo.SetActive(origAfterburnerActive);

                if (particleSystems != null && origPsActive != null)
                {
                    for (int i = 0; i < particleSystems.Length; i++)
                    {
                        if (particleSystems[i] != null)
                            particleSystems[i].gameObject.SetActive(origPsActive[i]);
                    }
                }

                if (particlesGo != null)
                    particlesGo.SetActive(origParticlesGoActive);

                if (unitTransform != null)
                {
                    unitTransform.SetParent(origParent, true);
                    unitTransform.position = origPos;
                    unitTransform.rotation = origRot;
                }
            }
        }

        private static void TryRefineFramingPass(
            Camera cam,
            Transform camTf,
            RenderTexture origRtmRt,
            ref int width,
            ref int height,
            ref float finalOrthoSize,
            int maxTexSize)
        {
            int scoutW = width;
            int scoutH = height;
            const int MaxScoutDim = 2048;
            int maxDim = Mathf.Max(scoutW, scoutH);
            if (maxDim > MaxScoutDim)
            {
                float s = (float)MaxScoutDim / maxDim;
                scoutW = Mathf.Max(16, Mathf.RoundToInt(scoutW * s));
                scoutH = Mathf.Max(16, Mathf.RoundToInt(scoutH * s));
            }

            // Expand Scout Pass frustum by 20% on all sides so wheels, rotor tips, or antennas slightly outside GetMaxBounds are never clipped.
            const float ScoutMargin = 1.20f;
            float scoutOrthoSize = finalOrthoSize * ScoutMargin;
            float worldHeight1 = 2f * scoutOrthoSize;
            float worldWidth1 = worldHeight1 * ((float)scoutW / scoutH);

            RenderTexture scoutRt = null;
            Texture2D scoutTex = null;
            RenderTexture prevActive = RenderTexture.active;

            try
            {
                RenderTextureDescriptor scoutDesc = origRtmRt != null
                    ? origRtmRt.descriptor
                    : new RenderTextureDescriptor(scoutW, scoutH, RenderTextureFormat.ARGB32, 24);
                scoutDesc.width = scoutW;
                scoutDesc.height = scoutH;

                scoutRt = new RenderTexture(scoutDesc);
                cam.targetTexture = scoutRt;
                cam.orthographicSize = scoutOrthoSize;
                cam.Render();

                scoutTex = new Texture2D(scoutW, scoutH, TextureFormat.ARGB32, false, false);
                RenderTexture.active = scoutRt;
                scoutTex.ReadPixels(new Rect(0f, 0f, scoutW, scoutH), 0, 0, false);
                RenderTexture.active = prevActive;

                Color32[] pixels = scoutTex.GetPixels32();
                int minX = scoutW;
                int maxX = -1;
                int minY = scoutH;
                int maxY = -1;
                const byte AlphaThreshold = 5;

                for (int y = 0; y < scoutH; y++)
                {
                    int rowOffset = y * scoutW;
                    for (int x = 0; x < scoutW; x++)
                    {
                        if (pixels[rowOffset + x].a > AlphaThreshold)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX < minX || maxY < minY)
                    return;

                int visPxW = maxX - minX + 1;
                int visPxH = maxY - minY + 1;
                float visWorldW = ((float)visPxW / scoutW) * worldWidth1;
                float visWorldH = ((float)visPxH / scoutH) * worldHeight1;

                if (visWorldW <= 0.001f || visWorldH <= 0.001f)
                    return;

                // 0.8% total padding (~4 px per side at 1024 px width) so anti-aliased edges never touch the border.
                const float PaddingFraction = 0.008f;
                float paddedWorldW = visWorldW * (1f + PaddingFraction);
                float paddedWorldH = visWorldH * (1f + PaddingFraction);

                float centerOffsetNormX = (0.5f * (minX + maxX) - 0.5f * (scoutW - 1)) / scoutW;
                float centerOffsetNormY = (0.5f * (minY + maxY) - 0.5f * (scoutH - 1)) / scoutH;

                Vector3 worldShift = cam.transform.right * (centerOffsetNormX * worldWidth1)
                                   + cam.transform.up    * (centerOffsetNormY * worldHeight1);
                camTf.position += worldShift;

                float tightAspect = paddedWorldH / paddedWorldW;
                width = TargetWidth;
                height = Mathf.Max(1, Mathf.RoundToInt(width * tightAspect));

                if (height > maxTexSize)
                {
                    float scale = (float)maxTexSize / height;
                    height = maxTexSize;
                    width = Mathf.Max(1, Mathf.RoundToInt(width * scale));
                }

                float finalCamAspect = (float)width / height;
                float halfH = 0.5f * paddedWorldH;
                float halfWAsH = 0.5f * paddedWorldW / finalCamAspect;
                finalOrthoSize = Mathf.Max(halfH, halfWAsH);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ProfileGenerator] Tight framing scout pass fallback: {ex.Message}");
            }
            finally
            {
                RenderTexture.active = prevActive;
                if (scoutTex != null)
                    UnityEngine.Object.DestroyImmediate(scoutTex);
                if (scoutRt != null)
                {
                    if (cam.targetTexture == scoutRt)
                        cam.targetTexture = null;
                    scoutRt.Release();
                    UnityEngine.Object.DestroyImmediate(scoutRt);
                }
            }
        }

        private readonly struct QuantizedVertexKey : IEquatable<QuantizedVertexKey>
        {
            private readonly int _x;
            private readonly int _y;
            private readonly int _z;

            public QuantizedVertexKey(Vector3 v)
            {
                const float Scale = 2000f;
                _x = Mathf.RoundToInt(v.x * Scale);
                _y = Mathf.RoundToInt(v.y * Scale);
                _z = Mathf.RoundToInt(v.z * Scale);
            }

            public bool Equals(QuantizedVertexKey other) =>
                _x == other._x && _y == other._y && _z == other._z;

            public override bool Equals(object obj) =>
                obj is QuantizedVertexKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = _x * 73856093;
                    h = (h * 397) ^ (_y * 19349663);
                    h = (h * 397) ^ (_z * 83492791);
                    return h;
                }
            }
        }

        private static void ApplyHardEdgeNormals(
            GameObject root,
            float smoothAngleDeg,
            out List<(MeshFilter mf, Mesh origMesh)> modifiedFilters,
            out List<Mesh> createdMeshes)
        {
            modifiedFilters = null;
            createdMeshes = null;
            if (root == null) return;

            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            if (filters == null || filters.Length == 0) return;

            var rebuiltCache = new Dictionary<Mesh, Mesh>();
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null) continue;
                Mesh src = mf.sharedMesh;
                if (src == null || !src.isReadable || src.vertexCount == 0)
                    continue;

                if (!rebuiltCache.TryGetValue(src, out Mesh fixedMesh))
                {
                    fixedMesh = BuildHardEdgeMesh(src, smoothAngleDeg);
                    rebuiltCache[src] = fixedMesh;
                    if (fixedMesh != null)
                    {
                        createdMeshes ??= new List<Mesh>();
                        createdMeshes.Add(fixedMesh);
                    }
                }

                if (fixedMesh != null)
                {
                    modifiedFilters ??= new List<(MeshFilter, Mesh)>();
                    modifiedFilters.Add((mf, src));
                    mf.sharedMesh = fixedMesh;
                }
            }
        }

        private static Mesh BuildHardEdgeMesh(Mesh src, float smoothAngleDeg)
        {
            Vector3[] srcVerts = src.vertices;
            if (srcVerts == null || srcVerts.Length == 0)
                return null;

            int subMeshCount = Mathf.Max(1, src.subMeshCount);
            int[][] subTris = new int[subMeshCount][];
            int totalCornerCount = 0;
            for (int s = 0; s < subMeshCount; s++)
            {
                if (src.GetTopology(s) != MeshTopology.Triangles)
                    return null;
                int[] tris = src.GetTriangles(s);
                subTris[s] = tris;
                totalCornerCount += tris.Length;
            }

            if (totalCornerCount < 3)
                return null;

            int triCount = totalCornerCount / 3;
            int[] cornerSrcVert = new int[totalCornerCount];
            int[] cornerPosBucketHead = new int[totalCornerCount];
            int[] nextCornerSamePos = new int[totalCornerCount];
            float[] cornerAngleWeight = new float[totalCornerCount];
            Vector3[] triNormals = new Vector3[triCount];

            var bucketHeadByPos = new Dictionary<QuantizedVertexKey, int>(srcVerts.Length);
            int writeIdx = 0;

            for (int s = 0; s < subMeshCount; s++)
            {
                int[] tris = subTris[s];
                for (int k = 0; k + 2 < tris.Length; k += 3)
                {
                    int i0 = tris[k];
                    int i1 = tris[k + 1];
                    int i2 = tris[k + 2];

                    Vector3 p0 = srcVerts[i0];
                    Vector3 p1 = srcVerts[i1];
                    Vector3 p2 = srcVerts[i2];

                    Vector3 e01 = p1 - p0;
                    Vector3 e02 = p2 - p0;
                    Vector3 e12 = p2 - p1;

                    Vector3 cross = Vector3.Cross(e01, e02);
                    float crossMag = cross.magnitude;
                    Vector3 fNorm = crossMag > 1e-12f ? (cross / crossMag) : Vector3.up;
                    int triIdx = writeIdx / 3;
                    triNormals[triIdx] = fNorm;

                    Vector3 d01 = e01.sqrMagnitude > 1e-12f ? e01.normalized : Vector3.right;
                    Vector3 d02 = e02.sqrMagnitude > 1e-12f ? e02.normalized : Vector3.forward;
                    Vector3 d12 = e12.sqrMagnitude > 1e-12f ? e12.normalized : Vector3.up;

                    float a0 = Mathf.Max(1e-4f, Mathf.Acos(Mathf.Clamp(Vector3.Dot(d01, d02), -1f, 1f)));
                    float a1 = Mathf.Max(1e-4f, Mathf.Acos(Mathf.Clamp(Vector3.Dot(-d01, d12), -1f, 1f)));
                    float a2 = Mathf.Max(1e-4f, Mathf.PI - a0 - a1);

                    int[] triVerts = { i0, i1, i2 };
                    float[] triAngles = { a0, a1, a2 };

                    for (int v = 0; v < 3; v++)
                    {
                        int cIdx = writeIdx++;
                        int srcV = triVerts[v];
                        cornerSrcVert[cIdx] = srcV;
                        cornerAngleWeight[cIdx] = triAngles[v];

                        var key = new QuantizedVertexKey(srcVerts[srcV]);
                        if (bucketHeadByPos.TryGetValue(key, out int prevHead))
                        {
                            nextCornerSamePos[cIdx] = prevHead;
                            bucketHeadByPos[key] = cIdx;
                        }
                        else
                        {
                            nextCornerSamePos[cIdx] = -1;
                            bucketHeadByPos[key] = cIdx;
                        }
                    }
                }
            }

            // Cache final bucket head on every corner so normal averaging is a tight array walk.
            foreach (int head in bucketHeadByPos.Values)
            {
                for (int c = head; c >= 0; c = nextCornerSamePos[c])
                    cornerPosBucketHead[c] = head;
            }

            float cosThreshold = Mathf.Cos(Mathf.Clamp(smoothAngleDeg, 0f, 180f) * Mathf.Deg2Rad);

            Vector2[] srcUv = src.uv;
            Vector2[] srcUv2 = src.uv2;
            Color32[] srcColors = src.colors32;
            bool hasUv = srcUv != null && srcUv.Length == srcVerts.Length;
            bool hasUv2 = srcUv2 != null && srcUv2.Length == srcVerts.Length;
            bool hasColors = srcColors != null && srcColors.Length == srcVerts.Length;

            var outVerts = new List<Vector3>(srcVerts.Length);
            var outNormals = new List<Vector3>(srcVerts.Length);
            List<Vector2> outUv = hasUv ? new List<Vector2>(srcVerts.Length) : null;
            List<Vector2> outUv2 = hasUv2 ? new List<Vector2>(srcVerts.Length) : null;
            List<Color32> outColors = hasColors ? new List<Color32>(srcVerts.Length) : null;

            // Chain emitted vertices by source vertex index so flat surfaces share vertices without duplicating UV seams.
            int[] firstOutForSrcVert = new int[srcVerts.Length];
            for (int i = 0; i < firstOutForSrcVert.Length; i++)
                firstOutForSrcVert[i] = -1;
            var nextOutSameSrcVert = new List<int>(srcVerts.Length);

            int[][] outSubTris = new int[subMeshCount][];
            int cornerCursor = 0;

            for (int s = 0; s < subMeshCount; s++)
            {
                int triLen = (subTris[s].Length / 3) * 3;
                int[] outTris = new int[triLen];
                for (int k = 0; k < triLen; k++)
                {
                    int c = cornerCursor++;
                    int srcV = cornerSrcVert[c];
                    Vector3 baseNorm = triNormals[c / 3];

                    Vector3 accumNorm = Vector3.zero;
                    for (int q = cornerPosBucketHead[c]; q >= 0; q = nextCornerSamePos[q])
                    {
                        Vector3 qNorm = triNormals[q / 3];
                        if (Vector3.Dot(baseNorm, qNorm) >= cosThreshold)
                            accumNorm += qNorm * cornerAngleWeight[q];
                    }

                    Vector3 finalNorm = accumNorm.sqrMagnitude > 1e-12f ? accumNorm.normalized : baseNorm;

                    int matchedOut = -1;
                    for (int cand = firstOutForSrcVert[srcV]; cand >= 0; cand = nextOutSameSrcVert[cand])
                    {
                        if (Vector3.Dot(outNormals[cand], finalNorm) >= 0.9995f)
                        {
                            matchedOut = cand;
                            break;
                        }
                    }

                    if (matchedOut < 0)
                    {
                        matchedOut = outVerts.Count;
                        outVerts.Add(srcVerts[srcV]);
                        outNormals.Add(finalNorm);
                        if (hasUv) outUv.Add(srcUv[srcV]);
                        if (hasUv2) outUv2.Add(srcUv2[srcV]);
                        if (hasColors) outColors.Add(srcColors[srcV]);

                        nextOutSameSrcVert.Add(firstOutForSrcVert[srcV]);
                        firstOutForSrcVert[srcV] = matchedOut;
                    }

                    outTris[k] = matchedOut;
                }
                outSubTris[s] = outTris;
            }

            var dst = new Mesh
            {
                name = src.name + "_HardNormals",
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = IndexFormat.UInt32,
                subMeshCount = subMeshCount
            };
            dst.SetVertices(outVerts);
            dst.SetNormals(outNormals);
            if (hasUv) dst.SetUVs(0, outUv);
            if (hasUv2) dst.SetUVs(1, outUv2);
            if (hasColors) dst.SetColors(outColors);

            for (int s = 0; s < subMeshCount; s++)
                dst.SetTriangles(outSubTris[s], s, false);

            dst.RecalculateTangents();
            dst.RecalculateBounds();
            return dst;
        }

        public static bool CaptureSingleIni(string rawIniName, string folder, string modRootPath = null)
        {
            if (!Singleton<ObjectsManager>.InstanceExists(false) ||
                !Singleton<FileManager>.InstanceExists(false))
            {
                return SetError("Load into any mission or 3D scene first.");
            }

            string iniName = rawIniName.Trim().Trim('"');
            if (iniName.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
                iniName = iniName.Substring(0, iniName.Length - 4);

            var fm = Singleton<FileManager>.Instance;
            string foundRelPath = null;
            string foundFullPath = null;
            string defaultUnitType = "None";

            foreach (var (relPath, fallbackType) in new[]
            {
                ($"vessels/{iniName}.ini", "Vessel"),
                ($"aircraft/{iniName}.ini", "Aircraft"),
                ($"land_units/{iniName}.ini", "LandUnit")
            })
            {
                string full = fm.GetFile(relPath, LayerKind.All);
                if (!string.IsNullOrEmpty(full))
                {
                    foundRelPath = relPath;
                    foundFullPath = full;
                    defaultUnitType = fallbackType;
                    break;
                }
            }

            if (foundRelPath == null)
            {
                return SetError($"Unit '{iniName}' not found in vessels/, aircraft/, or land_units/.");
            }

            if (string.IsNullOrEmpty(modRootPath))
                modRootPath = ResolveModRootFromUnitFile(foundFullPath);

            string unitTypeStr = defaultUnitType;
            try
            {
                IniHandler ini = Utils.openIniFile(foundRelPath);
                if (ini != null)
                {
                    string read = ini.readValue("General", "UnitType", defaultUnitType);
                    if (!string.IsNullOrEmpty(read) && !string.Equals(read, "None", StringComparison.OrdinalIgnoreCase))
                        unitTypeStr = read;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ProfileGenerator] Could not read UnitType from {foundRelPath}: {ex.Message}");
            }

            Taskforce tf = Globals._playerTaskforce ?? Globals._enemyTaskforce ?? Globals._neutralTaskforce;
            GeoPosition center = Singleton<SceneCreator>.InstanceExists(false)
                ? Singleton<SceneCreator>.Instance.GeoCenterPosition
                : new GeoPosition();

            var om = Singleton<ObjectsManager>.Instance;
            ObjectBase tempObj = null;

            try
            {
                tempObj = SpawnTemporaryUnit(om, unitTypeStr, iniName, center, tf);
                if (tempObj == null)
                {
                    return SetError($"Failed to spawn temporary '{iniName}' (type={unitTypeStr}).");
                }

                bool isPlan = string.Equals(folder, "plans", StringComparison.OrdinalIgnoreCase);
                Vector3 camPos = isPlan ? new Vector3(0f, 1f, 0f) : new Vector3(1f, 0f, 0f);
                Vector3 lookVec = isPlan ? new Vector3(90f, 0f, 0f) : new Vector3(0f, -90f, 0f);

                return CaptureObjectProfile(folder, tempObj, camPos, lookVec, modRootPath);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ProfileGenerator] Error capturing '{iniName}': {ex}");
                return SetError($"Error capturing '{iniName}': {ex.Message}");
            }
            finally
            {
                CleanupTemporaryUnit(om, tempObj);
            }
        }

        public static void CaptureByIniName(string rawIniName, string folder, ConsoleView console)
        {
            if (CaptureSingleIni(rawIniName, folder))
                AppendConsoleLine(console, $"<Span Foreground='LimeGreen'>ProfileGenerator:</Span> {LastStatusMessage}");
            else
                AppendConsoleLine(console, $"<Span Foreground='Red'>ProfileGenerator:</Span> {LastStatusMessage}");
        }

        private static ObjectBase SpawnTemporaryUnit(ObjectsManager om, string unitTypeStr, string iniName, GeoPosition pos, Taskforce tf)
        {
            GeoPosition spawnPos = pos;
            switch (unitTypeStr.Trim().ToLowerInvariant())
            {
                case "submarine":
                    spawnPos._height = 0;
                    return om.createSubmarine("Default", "Default", iniName, 0, pos, spawnPos, 0, Vector3.zero, tf, "", false, "", false)
                        ?? om.createSubmarine("", "", iniName, 0, pos, spawnPos, 0, Vector3.zero, tf, "", false, "", false);

                case "helicopter":
                    spawnPos._height = 500;
                    return om.createHelicopter("Default", "Default", null, null, iniName, 0, pos, spawnPos, Vector3.zero, tf, "", false, false, "", false)
                        ?? om.createHelicopter("", "", null, null, iniName, 0, pos, spawnPos, Vector3.zero, tf, "", false, false, "", false);

                case "aircraft":
                case "vtol":
                case "stol":
                    spawnPos._height = 1000;
                    return om.createAircraft("Default", "Default", null, null, iniName, 0, pos, spawnPos, Vector3.zero, tf, false, true, "", false, false, "", false)
                        ?? om.createAircraft("", "", null, null, iniName, 0, pos, spawnPos, Vector3.zero, tf, false, true, "", false, false, "", false);

                case "landunit":
                case "land":
                case "airfield":
                    return om.createLandUnit("Default", "Default", iniName, 0, pos, spawnPos, 0, Vector3.zero, tf, "", "", false)
                        ?? om.createLandUnit("", "", iniName, 0, pos, spawnPos, 0, Vector3.zero, tf, "", "", false);

                default: // Vessel / Ship
                    spawnPos._height = 0;
                    return om.createShip("Default", "Default", iniName, 0, pos, spawnPos, 0, Vector3.zero, tf, "", false, "", false)
                        ?? om.createShip("", "", iniName, 0, pos, spawnPos, 0, Vector3.zero, tf, "", false, "", false);
            }
        }

        private static void CleanupTemporaryUnit(ObjectsManager om, ObjectBase tempObj)
        {
            if (tempObj == null) return;

            if (om != null)
            {
                foreach (FieldInfo listField in new[]
                {
                    OmListOfAllObjectsField,
                    OmListOfAllUnitsField,
                    OmListOfAllVesselObjectsField,
                    OmListOfAllAircraftObjectsField,
                    OmListOfAllPlayerVesselObjectsField,
                    OmListOfAllPlayerAircraftObjectsField,
                    OmListOfAllNonPlayerObjectsField
                })
                {
                    if (listField?.GetValue(om) is IList list)
                        list.Remove(tempObj);
                }
            }

            try
            {
                tempObj.destroyObject(false, false, default);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ProfileGenerator] destroyObject cleanup note: {ex.Message}");
            }

            try
            {
                if (tempObj != null && tempObj.gameObject != null)
                    UnityEngine.Object.DestroyImmediate(tempObj.gameObject);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ProfileGenerator] DestroyImmediate cleanup note: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(ConsoleView), "HandleInput")]
    public static class ConsoleHandleInputPatch
    {
        public static bool Prefix(ConsoleView __instance)
        {
            try
            {
                string raw = __instance.InputString;
                if (string.IsNullOrWhiteSpace(raw)) return true;

                string trimmed = raw.Trim();
                int spaceIdx = trimmed.IndexOf(' ');
                if (spaceIdx <= 0) return true;

                string cmd = trimmed.Substring(0, spaceIdx).Trim().ToLowerInvariant();
                if (cmd != "save_profile" && cmd != "save_plan") return true;

                string arg = trimmed.Substring(spaceIdx + 1).Trim();
                if (string.IsNullOrEmpty(arg)) return true;

                ProfileCaptureHelper.AppendConsoleLine(__instance, $"<Span Foreground='LimeGreen'>Command:</Span> <Span Foreground='Black'>{trimmed}</Span>");
                ProfileCaptureHelper.RecordExecutedCommand(__instance, trimmed);

                string folder = cmd == "save_plan" ? "plans" : "profiles";
                ProfileCaptureHelper.CaptureByIniName(arg, folder, __instance);
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ProfileGenerator] Error in HandleInput prefix: {ex}");
                return true;
            }
        }
    }

    [HarmonyPatch]
    public static class SaveProfileMethodPatch
    {
        public static MethodBase TargetMethod()
        {
            foreach (MethodInfo m in typeof(ConsoleView).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
            {
                if (m.Name.StartsWith("<.ctor>g__SaveProfile|", StringComparison.Ordinal) && m.GetParameters().Length == 4)
                    return m;
            }
            Debug.LogError("[ProfileGenerator] Could not find ConsoleView.<.ctor>g__SaveProfile| method.");
            return null;
        }

        public static bool Prefix(string folder, ObjectBase targetObject, Vector3 cameraPosition, Vector3 lookVector)
        {
            ProfileCaptureHelper.CaptureObjectProfile(folder, targetObject, cameraPosition, lookVector);
            return false;
        }
    }

    [HarmonyPatch(typeof(global::NoesisView), "ProcessEvent", new[] { typeof(UnityEngine.Event), typeof(bool), typeof(bool) })]
    public static class NoesisProcessEventPatch
    {
        public static bool Prefix(UnityEngine.Event ev)
        {
            if (!ProfileGeneratorOverlay.IsOpen || ev == null)
                return true;

            if (ev.isMouse || ev.type == EventType.ScrollWheel)
            {
                if (ProfileGeneratorOverlay.IsDragging ||
                    GUIUtility.hotControl != 0 ||
                    ProfileGeneratorOverlay.WindowRect.Contains(ev.mousePosition))
                {
                    return false;
                }
            }
            else if (ev.isKey && GUIUtility.keyboardControl != 0)
            {
                return false;
            }

            return true;
        }
    }
}
