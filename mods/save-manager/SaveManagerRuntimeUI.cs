using System;
using UnityEngine;

[assembly: System.Reflection.AssemblyTitle("Dreamtrace Save Manager")]
[assembly: System.Reflection.AssemblyProduct("Dreamtrace Save Manager")]
[assembly: System.Reflection.AssemblyVersion("1.4.4.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.4.4.0")]

namespace ShapeOfDreamsSaveManager
{
    public partial class ShapeOfDreamsSaveManager
    {
        private NativeSaveManagerUI _runtimeUi;

        private void InitializeRuntimeUI()
        {
            try
            {
                _runtimeUi = new NativeSaveManagerUI(this);
                _runtimeUi.Initialize();
                Debug.Log("[ShapeOfDreamsSaveManager] DewGUI Save Manager window initialized.");
            }
            catch (Exception ex)
            {
                if (_runtimeUi != null)
                {
                    _runtimeUi.Dispose();
                    _runtimeUi = null;
                }
                Debug.LogWarning("[ShapeOfDreamsSaveManager] DewGUI UI unavailable; IMGUI fallback remains active. " + ex);
            }
        }

        private void DisposeRuntimeUI()
        {
            if (_runtimeUi == null)
            {
                return;
            }

            _runtimeUi.Dispose();
            _runtimeUi = null;
        }

        private bool ToggleRuntimeUI()
        {
            if (_runtimeUi == null || !_runtimeUi.IsReady)
            {
                return false;
            }

            _runtimeUi.Toggle();
            return true;
        }

        private void TickRuntimeUI()
        {
            if (_runtimeUi != null)
            {
                _runtimeUi.Tick();
            }
        }

        private bool HasRuntimeUI()
        {
            return _runtimeUi != null && _runtimeUi.IsReady;
        }

        private bool IsRuntimeUIVisible()
        {
            return _runtimeUi != null && _runtimeUi.IsVisible;
        }

        private bool IsRuntimeDialogOpen()
        {
            return _runtimeUi != null && _runtimeUi.IsDialogOpen;
        }

        private void HideRuntimeUI()
        {
            if (_runtimeUi != null)
            {
                _runtimeUi.Hide();
            }
        }

        private void NotifyRuntimeUIChanged()
        {
            if (_runtimeUi != null)
            {
                _runtimeUi.MarkDirty();
            }
        }
    }
}

