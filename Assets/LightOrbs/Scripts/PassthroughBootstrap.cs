using System.Collections.Generic;
using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// Phase 0: make the app a passthrough MR app.
    /// Put on the same GameObject as OVRCameraRig (which has OVRManager). Also add an OVRPassthroughLayer
    /// to the rig. This script adds one if it is missing.
    /// Project/Inspector requirements (see SETUP.md):
    ///   OVRManager > Quest Features > General: Passthrough Support = Required, Hand Tracking Support = Hands Only
    ///   (or Controllers and Hands), Scene Support = Required, Anchor Support = Enabled.
    ///   OVRManager > Insight Passthrough > Enable Passthrough = on.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PassthroughBootstrap : MonoBehaviour
    {
        [Tooltip("Center-eye camera of the OVRCameraRig. Background must be transparent black for passthrough to show.")]
        public Camera centerEyeCamera;

        [Tooltip("Ask for the Scene (spatial data) permission at startup. MRUK also asks if this is off.")]
        public bool requestScenePermission = true;

        public OVRPassthroughLayer PassthroughLayer { get; private set; }

        void Awake()
        {
            // Turn on Insight passthrough (public field on OVRManager, verified in Core SDK v210).
            if (OVRManager.instance != null)
                OVRManager.instance.isInsightPassthroughEnabled = true;
            else
                Debug.LogWarning("[LightOrbs] No OVRManager found. Use the OVRCameraRig (or Camera Rig building block).");

            PassthroughLayer = GetComponentInChildren<OVRPassthroughLayer>();
            if (PassthroughLayer == null)
            {
                // Core SDK v210 always composites OVRPassthroughLayer as an underlay (see OVRPassthroughLayer.SyncToOverlay).
                PassthroughLayer = gameObject.AddComponent<OVRPassthroughLayer>();
            }
            PassthroughLayer.hidden = false;
            PassthroughLayer.textureOpacity = 1f;

            if (centerEyeCamera == null) centerEyeCamera = Camera.main;
            if (centerEyeCamera != null)
            {
                centerEyeCamera.clearFlags = CameraClearFlags.SolidColor;
                centerEyeCamera.backgroundColor = new Color(0, 0, 0, 0);
            }

            if (requestScenePermission && !OVRPermissionsRequester.IsPermissionGranted(OVRPermissionsRequester.Permission.Scene))
            {
                OVRPermissionsRequester.Request(new List<OVRPermissionsRequester.Permission> { OVRPermissionsRequester.Permission.Scene });
            }
        }

        /// <summary>Fade passthrough (used by the void/blackout effect).</summary>
        public void SetPassthroughOpacity(float a)
        {
            if (PassthroughLayer != null) PassthroughLayer.textureOpacity = Mathf.Clamp01(a);
        }
    }
}
