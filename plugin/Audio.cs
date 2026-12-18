using static Crossplay.Language;
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.WebRTC;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Crossplay
{
    public sealed partial class Plugin
    {
        private sealed class Channel
        {
            internal AudioStreamTrack Track;
            internal AudioSource Speaker;
            internal uint Workspace;
            internal ScammerWorkspaceWebRtc Display;
            internal bool Failed, Sending;

            internal void Close()
            {
                if (Speaker != null) { Speaker.Stop(); Destroy(Speaker.gameObject); }
                Track?.Dispose();
            }
        }

        private static readonly Dictionary<object, Channel> channels = new Dictionary<object, Channel>();
        private static readonly float[] samples = new float[480];
        private static System.Reflection.MethodInfo findDisplay;
        private static System.Reflection.FieldInfo sessions;
        private static int volume = 70;
        private static float showVolume;

        private static void SetupAudio()
        {
            var player = typeof(KolkataWebRtcPlayer);
            sessions = Field(player, "clientSessions");
            findDisplay = Method(player, "FindWorkspaceDisplay");
            patches.Patch(Method(player, "DisposeClientSession"),
                new HarmonyLib.HarmonyMethod(Method(typeof(Plugin), nameof(RemoveChannel))),
                new HarmonyLib.HarmonyMethod(Method(typeof(Plugin), nameof(CloseChannel))));
            Hook(player, "OnRemoteTrack", nameof(ReceiveAudio));
            Hook(player, "CreateAndSendOffer", nameof(OfferAudio), true);
        }

        private static void OfferAudio(object __0)
        {
            if (channels.ContainsKey(__0)) return;
            try
            {
                var peer = (RTCPeerConnection)Field(__0.GetType(), "Peer").GetValue(__0);
                var channel = new Channel { Track = new AudioStreamTrack(), Sending = true };
                channels.Add(__0, channel);
                peer.AddTrack(channel.Track);
            }
            catch (Exception e) { Log.LogWarning("No se pudo ofrecer audio. " + e.Message); }
        }

        private static void ReceiveAudio(object __0, RTCTrackEvent __1)
        {
            try
            {
                if (!(__1.Track is AudioStreamTrack track) || channels.ContainsKey(__0)) return;
                var id = (uint)Field(__0.GetType(), "WorkspaceNetId").GetValue(__0);
                var source = new GameObject("Crossplay · Monitor").AddComponent<AudioSource>();
                channels.Add(__0, new Channel { Track = track, Speaker = source, Workspace = id });
                source.volume = 0;
                source.loop = true;
                source.spatialBlend = 1;
                source.dopplerLevel = 0;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 1;
                source.maxDistance = 9;
                source.SetTrack(track);

            }
            catch (Exception e) { Log.LogWarning("No se pudo recibir audio. " + e.Message); }
        }

        private static void RemoveChannel(object __instance, uint __0, out Channel __state)
        {
            __state = null;
            try
            {
                var key = ((IDictionary)sessions.GetValue(__instance))[__0];
                if (key == null || !channels.TryGetValue(key, out var channel)) return;
                channels.Remove(key);
                __state = channel;
            }
            catch (Exception e) { Log.LogWarning(e.Message); }
        }

        private static void CloseChannel(Channel __state)
        {
            try
            {
                __state?.Close();
            }
            catch (Exception e) { Log.LogWarning(e.Message); }
        }

        private static void ClearAudio()
        {
            foreach (var channel in channels.Values) channel.Close();
            channels.Clear();
        }

        private static void UpdateAudio()
        {
            var keys = Keyboard.current;
            if (keys != null && Application.isFocused &&
                (keys.f7Key.wasPressedThisFrame || keys.f8Key.wasPressedThisFrame))
            {
                volume = Mathf.Clamp(volume + (keys.f8Key.wasPressedThisFrame ? 10 : -10), 0, 100);
                showVolume = Time.unscaledTime + 2;
            }
            foreach (var channel in channels.Values)
            {
                var source = channel.Speaker;
                if (source == null || channel.Failed) continue;
                try
                {
                    if (channel.Display == null)
                        channel.Display = findDisplay.Invoke(null, new object[]{channel.Workspace}) as ScammerWorkspaceWebRtc;
                    if (channel.Display == null) { source.volume = 0; continue; }
                    source.transform.position = channel.Display.DisplayWorldPosition;
                    source.volume = volume * 0.01f;
                }
                catch (Exception e) { source.volume = 0; channel.Failed = true; Log.LogWarning(e.Message); }
            }
        }

        private void OnGUI()
        {
            if (Time.unscaledTime < showVolume)
                GUI.Box(new Rect(20, 20, 240, 32), T("Crossplay · Monitores ", "Crossplay · Monitors ") + volume + "%");
        }

        internal static void SendAudio(WindowCapture capture)
        {
            for (int i = 0; i < 15 && capture.ReadSound(samples); i++)
                foreach (var channel in channels.Values)
                {
                    if (!channel.Sending || channel.Failed) continue;
                    try { channel.Track.SetData(samples, 1, 48000); }
                    catch (Exception e) { channel.Failed = true; Log.LogWarning(e.Message); }
                }
        }
    }
}
