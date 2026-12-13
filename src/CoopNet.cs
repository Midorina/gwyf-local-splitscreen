using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using kcp2k;
using Mirror;
using UnityEngine;

namespace GwyfSplitScreen
{
    /// <summary>
    /// Host: listens on KCP (localhost UDP) in addition to the game's Steam transport,
    /// so local guest windows and online Steam friends can both join.
    /// Guest: connects over KCP to the host window.
    /// A tiny TCP status port (Port + 1) tells guests when the host has started a game.
    /// </summary>
    internal static class CoopNet
    {
        static Transport _original;
        static MultiplexTransport _mux;
        static KcpTransport _kcp;
        static GameObject _root;

        static volatile bool _hosting;
        static Thread _statusThread;
        static TcpListener _statusListener;

        public static void UseHostTransport(NetworkManager nm)
        {
            if (!CoopConfig.IsHost) return;
            Transport current = nm.transport;
            if (current == null || current == _mux) { if (current == _mux) Transport.active = _mux; return; }
            if (!(current is MultiplexTransport)) _original = current;

            EnsureRoot();
            if (_kcp == null) _kcp = MakeKcp();
            if (_mux == null)
            {
                var go = new GameObject("GwyfMultiplex");
                go.SetActive(false);
                go.transform.SetParent(_root.transform);
                _mux = go.AddComponent<MultiplexTransport>();
                var list = new List<Transport>();
                if (_original != null) list.Add(_original);
                list.Add(_kcp);
                _mux.transports = list.ToArray();
                go.SetActive(true);
            }
            nm.transport = _mux;
            Transport.active = _mux;
            Plugin.Log.LogInfo($"Host transport: Multiplex[{_original?.GetType().Name}, KCP:{CoopConfig.Port}]");
        }

        public static void UseGuestTransport(NetworkManager nm)
        {
            EnsureRoot();
            if (_kcp == null) _kcp = MakeKcp();
            if (nm.transport != _kcp && !(nm.transport is KcpTransport)) _original = nm.transport;
            nm.transport = _kcp;
            Transport.active = _kcp;
            nm.networkAddress = CoopConfig.HostAddress;
            Plugin.Log.LogInfo($"Guest transport: KCP -> {CoopConfig.HostAddress}:{CoopConfig.Port}");
        }

        static void EnsureRoot()
        {
            if (_root != null) return;
            _root = new GameObject("GwyfTransports");
            UnityEngine.Object.DontDestroyOnLoad(_root);
        }

        static KcpTransport MakeKcp()
        {
            var go = new GameObject("GwyfKcp");
            go.SetActive(false);
            go.transform.SetParent(_root.transform);
            var kcp = go.AddComponent<KcpTransport>();
            kcp.port = CoopConfig.Port;
            kcp.DualMode = false; // plain IPv4 loopback is the most reliable under Wine
            kcp.Timeout = 15000;
            go.SetActive(true);
            return kcp;
        }

        // ---------- host status port ----------

        public static void HostTick()
        {
            _hosting = NetworkServer.active;
            if (_statusThread == null) StartStatusServer();
        }

        static void StartStatusServer()
        {
            _statusThread = new Thread(() =>
            {
                try
                {
                    _statusListener = new TcpListener(IPAddress.Loopback, CoopConfig.StatusPort);
                    _statusListener.Start();
                    Plugin.Log.LogInfo($"Status port listening on 127.0.0.1:{CoopConfig.StatusPort}");
                    while (true)
                    {
                        using (TcpClient c = _statusListener.AcceptTcpClient())
                        {
                            byte[] msg = Encoding.ASCII.GetBytes(_hosting ? "HOSTING\n" : "IDLE\n");
                            c.GetStream().Write(msg, 0, msg.Length);
                        }
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Status server stopped: " + e.Message);
                }
            }) { IsBackground = true, Name = "GwyfStatus" };
            _statusThread.Start();
        }

        // ---------- guest polling ----------

        /// <summary>Returns true if the host window reports a running game. Short blocking call.</summary>
        public static bool QueryHostHosting()
        {
            try
            {
                using (var c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect(CoopConfig.HostAddress, CoopConfig.StatusPort, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(250)) return false;
                    c.EndConnect(ar);
                    c.ReceiveTimeout = 250;
                    byte[] buf = new byte[16];
                    int n = c.GetStream().Read(buf, 0, buf.Length);
                    return Encoding.ASCII.GetString(buf, 0, n).StartsWith("HOSTING");
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
