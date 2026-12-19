using LightOrbs.Home;
using UnityEngine;

namespace LightOrbs
{
    /// <summary>
    /// Palm TV panel: a small world-space panel that follows the right palm when it faces up.
    /// Wire the button methods below to Interaction SDK poke buttons (PokeInteractable + InteractableUnityEventWrapper
    /// "When Select") in the Inspector. Kept separate from orb throws so volume never changes by accident.
    /// </summary>
    public class TvRemotePanel : MonoBehaviour
    {
        public RokuBridge roku;
        public string rokuIp = "192.0.2.126";
        public TrackedHand hand;
        public GameObject panelRoot;
        public float openThreshold = 0.65f;
        public Vector3 offset = new Vector3(0, 0.08f, 0);

        void Update()
        {
            if (panelRoot == null || hand == null) return;
            bool open = hand.IsTracked && Vector3.Dot(hand.PalmNormal, Vector3.up) > openThreshold;
            if (panelRoot.activeSelf != open) panelRoot.SetActive(open);
            if (!open) return;
            panelRoot.transform.position = hand.PalmPosition + offset;
            if (Camera.main != null)
                panelRoot.transform.rotation = Quaternion.LookRotation(panelRoot.transform.position - Camera.main.transform.position, Vector3.up);
        }

        void Key(string k) { if (roku != null) roku.Keypress(rokuIp, k); }
        public void Power() => Key("Power");
        public void PowerOn() => Key("PowerOn");
        public void PowerOff() => Key("PowerOff");
        public void VolumeUp() => Key("VolumeUp");
        public void VolumeDown() => Key("VolumeDown");
        public void Mute() => Key("VolumeMute");
        public void Play() => Key("Play");
        public void Home() => Key("Home");
        public void Back() => Key("Back");
        public void Up() => Key("Up");
        public void Down() => Key("Down");
        public void Left() => Key("Left");
        public void Right() => Key("Right");
        public void Select() => Key("Select");
        public void Hdmi(int n) => Key("InputHDMI" + Mathf.Clamp(n, 1, 4));
    }
}
