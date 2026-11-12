using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace OWDirectMP.Mod
{
    /// <summary>
    /// Pure visual hierarchy cloner for Outer Wilds player and ship models.
    /// Reconstructs clean GameObjects with MeshFilter/MeshRenderer/SkinnedMeshRenderer/Animator only.
    /// NEVER uses Object.Instantiate or DestroyImmediate on live game trees, avoiding all [RequireComponent]
    /// crashes and completely eliminating phantom SingularityController/Camera white-screen bugs.
    /// </summary>
    public static class ModelTemplateCache
    {
        public const string ThrusterTag = "__OWMP_THRUSTER";

        private static readonly BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private static GameObject? _cacheRoot;
        private static GameObject? _playerTemplate;
        private static GameObject? _shipTemplate;
        private static RuntimeAnimatorController? _cachedBaseAnimController;

        public static bool HasPlayerTemplate => _playerTemplate != null;
        public static bool HasShipTemplate => _shipTemplate != null;

        public static void EnsureTemplates(Action<string>? log = null)
        {
            EnsureCacheRoot();

            if (_playerTemplate == null)
            {
                _playerTemplate = BuildPlayerTemplate(log);
            }

            if (_shipTemplate == null)
            {
                _shipTemplate = BuildShipTemplate(log);
            }
        }

        public static GameObject? InstantiatePlayerVisual(Transform parent)
        {
            if (_playerTemplate == null)
                return null;

            var clone = Object.Instantiate(_playerTemplate, parent, false);
            clone.name = "OWPlayerVisual";
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale = Vector3.one;
            clone.SetActive(true);

            // Re-assign animator controller in case Unity resets it across inactive instantiations
            var anim = clone.GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                if (_cachedBaseAnimController != null && anim.runtimeAnimatorController == null)
                    anim.runtimeAnimatorController = _cachedBaseAnimController;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.applyRootMotion = false;
                anim.enabled = true;
            }

            return clone;
        }

        public static GameObject? InstantiateShipVisual(Transform parent)
        {
            if (_shipTemplate == null)
                return null;

            var clone = Object.Instantiate(_shipTemplate, parent, false);
            clone.name = "OWShipVisual";
            clone.SetActive(true);
            return clone;
        }

        public static void Clear()
        {
            _playerTemplate = null;
            _shipTemplate = null;
            _cachedBaseAnimController = null;
            if (_cacheRoot != null)
            {
                Object.Destroy(_cacheRoot);
                _cacheRoot = null;
            }
        }

        private static void EnsureCacheRoot()
        {
            if (_cacheRoot != null)
                return;

            _cacheRoot = new GameObject("OWDirectMP_TemplateCache");
            _cacheRoot.SetActive(false);
            Object.DontDestroyOnLoad(_cacheRoot);
        }

        private static GameObject? BuildPlayerTemplate(Action<string>? log)
        {
            try
            {
                Transform? playerTf = Locator.GetPlayerTransform();
                if (playerTf == null)
                    return null;

                var animCtrl = playerTf.GetComponentInChildren<PlayerAnimController>(true);
                if (animCtrl == null)
                    return null;

                var baseAnim = typeof(PlayerAnimController).GetField("_baseAnimController", PrivateInstance)?.GetValue(animCtrl) as RuntimeAnimatorController;
                var suitedGroup = typeof(PlayerAnimController).GetField("_suitedGroup", PrivateInstance)?.GetValue(animCtrl) as GameObject;
                var unsuitedGroup = typeof(PlayerAnimController).GetField("_unsuitedGroup", PrivateInstance)?.GetValue(animCtrl) as GameObject;

                _cachedBaseAnimController = baseAnim;

                // Gather jetpack thruster renderers
                var thrusterRenderers = new HashSet<Renderer>();
                FieldInfo? thrusterField = typeof(ThrusterFlameController).GetField("_thrusterRenderer", PrivateInstance);
                foreach (var tfc in playerTf.GetComponentsInChildren<ThrusterFlameController>(true))
                {
                    if (tfc == null) continue;
                    var mr = (thrusterField?.GetValue(tfc) as MeshRenderer) ?? tfc.GetComponent<MeshRenderer>();
                    if (mr != null) thrusterRenderers.Add(mr);
                }

                var wrapper = new GameObject("PlayerTemplateWrapper");
                wrapper.transform.SetParent(_cacheRoot!.transform, false);
                wrapper.transform.localPosition = playerTf.InverseTransformPoint(animCtrl.transform.position);
                wrapper.transform.localRotation = Quaternion.Inverse(playerTf.rotation) * animCtrl.transform.rotation;
                wrapper.transform.localScale = Vector3.one;

                var srcToDstMap = new Dictionary<Transform, Transform>();
                var clonedRoot = CloneHierarchyVisual(animCtrl.transform, wrapper.transform, thrusterRenderers, srcToDstMap);

                // Remap SkinnedMeshRenderer bones
                foreach (var smr in animCtrl.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (smr == null || smr.sharedMesh == null) continue;
                    if (!srcToDstMap.TryGetValue(smr.transform, out var dstTf)) continue;

                    var dstSmr = dstTf.gameObject.AddComponent<SkinnedMeshRenderer>();
                    dstSmr.sharedMesh = smr.sharedMesh;
                    dstSmr.sharedMaterials = smr.sharedMaterials;

                    Transform[] oldBones = smr.bones;
                    Transform[] newBones = new Transform[oldBones.Length];
                    for (int i = 0; i < oldBones.Length; i++)
                    {
                        if (oldBones[i] != null && srcToDstMap.TryGetValue(oldBones[i], out var mappedBone))
                            newBones[i] = mappedBone;
                        else
                            newBones[i] = oldBones[i];
                    }
                    dstSmr.bones = newBones;

                    if (smr.rootBone != null && srcToDstMap.TryGetValue(smr.rootBone, out var mappedRoot))
                        dstSmr.rootBone = mappedRoot;

                    dstSmr.updateWhenOffscreen = true;
                    dstSmr.shadowCastingMode = ShadowCastingMode.On;
                    dstSmr.enabled = true;
                }

                // Add clean Animator to cloned root
                var srcAnim = animCtrl.GetComponent<Animator>();
                var dstAnim = clonedRoot.AddComponent<Animator>();
                if (srcAnim != null)
                    dstAnim.avatar = srcAnim.avatar;
                dstAnim.runtimeAnimatorController = baseAnim ?? (srcAnim != null ? srcAnim.runtimeAnimatorController : null);
                dstAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                dstAnim.applyRootMotion = false;
                dstAnim.enabled = true;

                // Suited vs unsuited activation
                if (unsuitedGroup != null && srcToDstMap.TryGetValue(unsuitedGroup.transform, out var dstUnsuited))
                {
                    dstUnsuited.gameObject.SetActive(false);
                }
                if (suitedGroup != null && srcToDstMap.TryGetValue(suitedGroup.transform, out var dstSuited))
                {
                    dstSuited.gameObject.SetActive(true);
                    foreach (var r in dstSuited.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.gameObject.name.Contains(ThrusterTag))
                        {
                            r.enabled = false;
                            continue;
                        }
                        r.enabled = true;
                        r.shadowCastingMode = ShadowCastingMode.On;
                    }
                }

                log?.Invoke("[OWDirectMP] Pure visual reconstruction of Outer Wilds player model complete.");
                return wrapper;
            }
            catch (Exception ex)
            {
                log?.Invoke($"[OWDirectMP] Failed to build player template (pure visual): {ex.Message}");
                return null;
            }
        }

        private static GameObject? BuildShipTemplate(Action<string>? log)
        {
            try
            {
                Transform? shipTf = Locator.GetShipTransform();
                if (shipTf == null)
                    return null;

                // Gather ship thruster renderers
                var thrusterRenderers = new HashSet<Renderer>();
                FieldInfo? thrusterField = typeof(ThrusterFlameController).GetField("_thrusterRenderer", PrivateInstance);
                foreach (var tfc in shipTf.GetComponentsInChildren<ThrusterFlameController>(true))
                {
                    if (tfc == null) continue;
                    var mr = (thrusterField?.GetValue(tfc) as MeshRenderer) ?? tfc.GetComponent<MeshRenderer>();
                    if (mr != null) thrusterRenderers.Add(mr);
                }

                var srcToDstMap = new Dictionary<Transform, Transform>();
                var shipClone = CloneHierarchyVisual(shipTf, _cacheRoot!.transform, thrusterRenderers, srcToDstMap);
                shipClone.name = "ShipTemplate";
                shipClone.transform.localPosition = Vector3.zero;
                shipClone.transform.localRotation = Quaternion.identity;
                shipClone.transform.localScale = Vector3.one;

                log?.Invoke("[OWDirectMP] Pure visual reconstruction of Outer Wilds ship model complete.");
                return shipClone;
            }
            catch (Exception ex)
            {
                log?.Invoke($"[OWDirectMP] Failed to build ship template (pure visual): {ex.Message}");
                return null;
            }
        }

        private static GameObject CloneHierarchyVisual(
            Transform src,
            Transform dstParent,
            HashSet<Renderer> thrusters,
            Dictionary<Transform, Transform> map)
        {
            var dstObj = new GameObject(src.name);
            dstObj.layer = 0; // Default layer visible to player cameras
            dstObj.transform.SetParent(dstParent, false);
            dstObj.transform.localPosition = src.localPosition;
            dstObj.transform.localRotation = src.localRotation;
            dstObj.transform.localScale = src.localScale;
            dstObj.SetActive(src.gameObject.activeSelf);

            map[src] = dstObj.transform;

            // Copy MeshFilter & MeshRenderer if present, valid, and not blacklisted
            var mf = src.GetComponent<MeshFilter>();
            var mr = src.GetComponent<MeshRenderer>();
            if (mf != null && mr != null && mf.sharedMesh != null && mr.enabled)
            {
                bool isThruster = thrusters.Contains(mr);
                bool isShadowsOnly = mr.shadowCastingMode == ShadowCastingMode.ShadowsOnly;
                bool isProxyShadow = src.GetComponent<ProxyShadowCaster>() != null;

                if (!isShadowsOnly && !isProxyShadow)
                {
                    var newMf = dstObj.AddComponent<MeshFilter>();
                    newMf.sharedMesh = mf.sharedMesh;

                    var newMr = dstObj.AddComponent<MeshRenderer>();
                    newMr.sharedMaterials = mr.sharedMaterials;
                    newMr.shadowCastingMode = ShadowCastingMode.On;

                    if (isThruster)
                    {
                        dstObj.name += ThrusterTag;
                        newMr.enabled = false;
                    }
                    else
                    {
                        newMr.enabled = true;
                    }
                }
            }

            // Recurse into children, pruning blacklisted dangerous subtrees (Singularity, Camera, Canvas)
            for (int i = 0; i < src.childCount; i++)
            {
                Transform child = src.GetChild(i);
                if (child == null)
                    continue;

                if (ShouldPruneSubtree(child))
                    continue;

                CloneHierarchyVisual(child, dstObj.transform, thrusters, map);
            }

            return dstObj;
        }

        private static bool ShouldPruneSubtree(Transform node)
        {
            if (node.GetComponent<Camera>() != null) return true;
            if (node.GetComponent<Canvas>() != null) return true;
            if (node.GetComponent<SingularityController>() != null) return true;
            if (node.GetComponent<ProxyShadowCaster>() != null) return true;

            string name = node.name;
            if (name.IndexOf("Singularity", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (name.IndexOf("BlackHole", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (name.IndexOf("WhiteHole", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (name.IndexOf("StreamingController", StringComparison.OrdinalIgnoreCase) >= 0) return true;

            return false;
        }
    }
}
