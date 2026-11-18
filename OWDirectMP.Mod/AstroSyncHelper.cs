using System.Collections.Generic;
using OWDirectMP.Shared;
using UnityEngine;

namespace OWDirectMP.Mod
{
    public static class AstroSyncHelper
    {
        private static readonly AstroObject.Name[] SupportedNames =
        {
            AstroObject.Name.Sun,
            AstroObject.Name.CaveTwin,
            AstroObject.Name.TowerTwin,
            AstroObject.Name.TimberHearth,
            AstroObject.Name.BrittleHollow,
            AstroObject.Name.GiantsDeep,
            AstroObject.Name.DarkBramble,
            AstroObject.Name.Comet,
            AstroObject.Name.WhiteHole,
            AstroObject.Name.WhiteHoleTarget,
            AstroObject.Name.QuantumMoon,
            AstroObject.Name.RingWorld,
            AstroObject.Name.ProbeCannon,
            AstroObject.Name.HourglassTwins,
            AstroObject.Name.TimberMoon,
            AstroObject.Name.VolcanicMoon,
            AstroObject.Name.SunStation,
            AstroObject.Name.MapSatellite,
            AstroObject.Name.DreamWorld,
            AstroObject.Name.Eye
        };

        private static readonly List<AstroObject> CachedBodies = new List<AstroObject>(16);

        public static void RefreshCache()
        {
            CachedBodies.Clear();
            foreach (var name in SupportedNames)
            {
                AstroObject? astro = Locator.GetAstroObject(name);
                if (astro != null)
                {
                    CachedBodies.Add(astro);
                }
            }
        }

        public static void ClearCache()
        {
            CachedBodies.Clear();
        }

        public static AstroObject? GetBestReference(Vector3 worldPos)
        {
            if (LoadManager.GetCurrentScene() == OWScene.EyeOfTheUniverse)
            {
                AstroObject? eye = Locator.GetAstroObject(AstroObject.Name.Eye);
                if (eye != null)
                    return eye;
            }

            if (!PlayerState.InDreamWorld())
            {
                AstroObject? rw = Locator.GetAstroObject(AstroObject.Name.RingWorld);
                if (rw != null)
                {
                    float distSq = (rw.transform.position - worldPos).sqrMagnitude;
                    if (distSq < 1000000f || PlayerState.InCloakingField())
                        return rw;
                }
            }

            OWRigidbody? playerBody = Locator.GetPlayerBody();
            if (playerBody != null && (playerBody.GetPosition() - worldPos).sqrMagnitude < 64f)
            {
                if (PlayerState.InDreamWorld())
                {
                    AstroObject? dw = Locator.GetAstroObject(AstroObject.Name.DreamWorld);
                    if (dw != null)
                        return dw;
                }

                if ((Locator.GetRingWorldController() != null && Locator.GetRingWorldController().isPlayerInside) ||
                    PlayerState.InCloakingField())
                {
                    AstroObject? rw = Locator.GetAstroObject(AstroObject.Name.RingWorld);
                    if (rw != null)
                        return rw;
                }
            }

            if (CachedBodies.Count == 0)
                RefreshCache();

            AstroObject? best = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < CachedBodies.Count; i++)
            {
                AstroObject astro = CachedBodies[i];
                if (astro == null)
                    continue;

                // Keep Sun as fallback rather than beating closer bodies unless actually closest
                float dSq = (astro.transform.position - worldPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = astro;
                }
            }

            return best ?? Locator.GetAstroObject(AstroObject.Name.Sun);
        }

        public static AstroObject? ResolveReference(int refBodyId)
        {
            if (refBodyId > 1)
            {
                AstroObject? astro = Locator.GetAstroObject((AstroObject.Name)refBodyId);
                if (astro != null)
                    return astro;
            }
            return Locator.GetAstroObject(AstroObject.Name.Sun);
        }

        public static void ToLocal(
            OWRigidbody body,
            AstroObject refAstro,
            out int refBodyId,
            out NetVec3 localPos,
            out NetQuat localRot,
            out NetVec3 localVel)
        {
            refBodyId = (int)refAstro.GetAstroObjectName();

            Vector3 bodyPos = body.GetPosition();
            Vector3 lp = refAstro.transform.InverseTransformPoint(bodyPos);
            Quaternion lr = Quaternion.Inverse(refAstro.transform.rotation) * body.GetRotation();
            OWRigidbody astroRb = refAstro.GetOWRigidbody();
            Vector3 refVelAtPoint = astroRb != null ? astroRb.GetPointVelocity(bodyPos) : Vector3.zero;
            Vector3 lv = refAstro.transform.InverseTransformDirection(body.GetVelocity() - refVelAtPoint);

            localPos = new NetVec3(lp.x, lp.y, lp.z);
            localRot = new NetQuat(lr.x, lr.y, lr.z, lr.w);
            localVel = new NetVec3(lv.x, lv.y, lv.z);
        }

        public static bool TryToWorld(
            int refBodyId,
            Vector3 localPos,
            Quaternion localRot,
            out Vector3 worldPos,
            out Quaternion worldRot)
        {
            AstroObject? refAstro = ResolveReference(refBodyId);
            if (refAstro == null)
            {
                worldPos = Vector3.zero;
                worldRot = Quaternion.identity;
                return false;
            }

            worldPos = refAstro.transform.TransformPoint(localPos);
            worldRot = refAstro.transform.rotation * localRot;
            return true;
        }

        public static Vector3 ToWorldVelocity(AstroObject refAstro, Vector3 localVel)
        {
            Vector3 worldRelVel = refAstro.transform.TransformDirection(localVel);
            OWRigidbody astroRb = refAstro.GetOWRigidbody();
            return astroRb != null ? (worldRelVel + astroRb.GetVelocity()) : worldRelVel;
        }

        public static Vector3 ToWorldVelocityAtPoint(AstroObject refAstro, Vector3 localVel, Vector3 worldPos)
        {
            Vector3 worldRelVel = refAstro.transform.TransformDirection(localVel);
            OWRigidbody astroRb = refAstro.GetOWRigidbody();
            return astroRb != null ? (worldRelVel + astroRb.GetPointVelocity(worldPos)) : worldRelVel;
        }
    }
}
