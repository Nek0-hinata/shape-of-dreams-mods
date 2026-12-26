using System;
using System.Collections.Generic;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace ShapeOfDreamsDreamSight.Vfx
{
    /// <summary>
    /// Layer 1 of DreamSight's 3-Layer Zero-Magenta Defense.
    /// Instead of synchronously calling DestroyImmediate(material) inside DewResources.ClearAllVariants
    /// (which rips GPU materials out from under mid-flight projectiles and active DewEffect pooled clones),
    /// retired variant materials are held in a deferred graveyard and destroyed safely on room transitions
    /// or after a 20-second grace period (or immediately on mod unload).
    /// </summary>
    internal sealed class MaterialLifecycleVault
    {
        private sealed class RetiredBatch
        {
            public List<Material> Materials;
            public float RetireTime;
        }

        private const float DefaultGraceSeconds = 20f;
        private readonly List<RetiredBatch> _graveyard = new List<RetiredBatch>();
        private int _totalRetiredCount;
        private int _totalDisposedCount;

        public int PendingMaterialCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _graveyard.Count; i++)
                {
                    if (_graveyard[i].Materials != null) total += _graveyard[i].Materials.Count;
                }
                return total;
            }
        }

        public int TotalDisposedCount
        {
            get { return _totalDisposedCount; }
        }

        public int TotalRetiredCount
        {
            get { return _totalRetiredCount; }
        }

        public void Retire(List<Material> materials)
        {
            if (materials == null || materials.Count == 0) return;

            RetiredBatch batch = new RetiredBatch();
            batch.Materials = materials;
            batch.RetireTime = Time.unscaledTime;
            _graveyard.Add(batch);
            _totalRetiredCount += materials.Count;
        }

        public bool Tick(float unscaledTime)
        {
            if (_graveyard.Count == 0) return false;

            bool destroyedAny = false;
            for (int i = _graveyard.Count - 1; i >= 0; i--)
            {
                RetiredBatch batch = _graveyard[i];
                if (unscaledTime - batch.RetireTime < DefaultGraceSeconds) continue;
                DestroyBatch(batch);
                _graveyard.RemoveAt(i);
                destroyedAny = true;
            }
            return destroyedAny;
        }

        public void FlushOnRoomTransition()
        {
            // Room transitions invoke EffectAutoDestroy.DestroyAll() and flush inactive room effects,
            // making it the safest deterministic moment to destroy retired variant materials.
            FlushAll(false);
        }

        public void FlushAll(bool immediate)
        {
            for (int i = _graveyard.Count - 1; i >= 0; i--)
            {
                DestroyBatch(_graveyard[i], immediate);
            }
            _graveyard.Clear();
        }

        private void DestroyBatch(RetiredBatch batch)
        {
            DestroyBatch(batch, false);
        }

        private void DestroyBatch(RetiredBatch batch, bool immediate)
        {
            if (batch == null || batch.Materials == null) return;
            for (int i = 0; i < batch.Materials.Count; i++)
            {
                Material m = batch.Materials[i];
                if (m == null) continue;
                try
                {
                    if (immediate) UObject.DestroyImmediate(m);
                    else UObject.Destroy(m);
                    _totalDisposedCount++;
                }
                catch
                {
                }
            }
            batch.Materials.Clear();
        }
    }
}
