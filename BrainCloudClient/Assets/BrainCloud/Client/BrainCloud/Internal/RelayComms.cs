// Copyright 2026 bitHeads, Inc. All Rights Reserved.
//----------------------------------------------------
// brainCloud client source code
//----------------------------------------------------

// Uncomment this to have packet log
#define BC_DEBUG_RELAY_LOGS_ENABLED

namespace BrainCloud.Internal
{
    using JsonFx.Json;
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;

    internal sealed class RelayComms : IRelayTransportListener, IDirectMeshListener
    {
        #region public consts
        public const int MAX_PACKETSIZE = 1024;

        public const byte MAX_PLAYERS = 40;
        public const byte INVALID_NET_ID = MAX_PLAYERS;

        public const byte CL2RS_CONNECT = 0;
        public const byte CL2RS_DISCONNECT = 1;
        public const byte CL2RS_RELAY = 2;
        public const byte CL2RS_ACK = 3;
        public const byte CL2RS_PING = 4;
        public const byte CL2RS_RSMG_ACK = 5;
        public const byte CL2RS_ENDMATCH = 6;

        public const byte RS2CL_RSMG = 0;
        public const byte RS2CL_DISCONNECT = 1;
        public const byte RS2CL_RELAY = 2;
        public const byte RS2CL_ACK = 3;
        public const byte RS2CL_PONG = 4;
        #endregion

        private const int MAX_RSMG_HISTORY = 50;

        private const int CONNECT_RESEND_INTERVAL_S = 2;

        /// <summary>
        /// Last Synced Ping
        /// </summary>
        public long Ping { get; private set; }

        /// <summary>
        /// Room Server Comms Constructor
        /// </summary>
        public RelayComms(BrainCloudClient in_client)
        {
            m_clientRef = in_client;
            m_channel = new RelayReliableChannel(() => m_clientRef.LoggingEnabled, message => m_clientRef.Log(message));
            // Cached: converting a method group to a delegate allocates each time, and these run every frame
            m_sendDelegate = send;
            m_queueRelayEventDelegate = queueRelayEvent;
        }

        /// <summary>
        /// Start off a connection, based off connection type to brainClouds Relay Servers.  Connect options come in from "ROOM_ASSIGNED" lobby callback
        /// </summary>
        /// <param name="in_connectionType"></param>
        /// <param name="in_options">
        ///             connectionOptions["ssl"] = false;
        ///             connectionOptions["host"] = "168.0.1.192";
        ///             connectionOptions["port"] = 9000;
        ///             connectionOptions["passcode"] = ""somePasscode"
        ///             connectionOptions["lobbyId"] = "55555:v5v:001";
        ///</param>
        /// <param name="in_success"></param>
        /// <param name="in_failure"></param>
        /// <param name="cb_object"></param>
        public void Connect(RelayConnectionType in_connectionType, RelayConnectOptions in_options, SuccessCallback in_success = null, FailureCallback in_failure = null, object cb_object = null)
        {
#if UNITY_WEBGL
            if (in_connectionType != RelayConnectionType.WEBSOCKET)
            {
                if (m_clientRef.LoggingEnabled)
                {
                    m_clientRef.Log("Non-WebSocket Connection Type Requested, on WEBGL.  Please connect via WebSocket.");
                }

                if (in_failure != null)
                    in_failure(403, ReasonCodes.CLIENT_NETWORK_ERROR_TIMEOUT, buildRSRequestError("Non-WebSocket Connection Type Requested, on WEBGL.  Please connect via WebSocket."), cb_object);
                return;
            }
#endif
            Ping = 999;
            if (!IsConnected() && (m_clientRef.IsAuthenticated() || AssumeAuthenticatedForTests))
            {
                m_lastRecvTime = m_clientRef.NowMs;
                m_lastNowMS = m_clientRef.NowMs;
                m_endMatchRequested = false;
                // the callback
                m_connectOptions = in_options;
                m_connectedSuccessCallback = in_success;
                m_connectionFailureCallback = in_failure;
                m_connectedObj = cb_object;
                // connection type
                m_connectionType = in_connectionType;
                // now connect
                startReceivingRSConnectionAsync();
            }
            else if (!m_clientRef.IsAuthenticated())
            {
                if (m_clientRef.LoggingEnabled)
                {
                    m_clientRef.Log("Relay: Connect called before calling authentication request. Disabling Relay.");
                }

                if (in_failure != null)
                {
                    in_failure(StatusCodes.FORBIDDEN, ReasonCodes.RS_NO_API_SESSION_ERROR, buildRSRequestError("Relay: Connect called before calling authentication request. Disabling Relay."), cb_object);
                }
            }
        }

        /// <summary>
        /// Disables relay event for this session.
        /// </summary>
        public void Disconnect()
        {
            if (IsConnected())
            {
                if (m_mesh != null) m_mesh.SendDisconnect();
                else send(buildDisconnectRequest());

                m_channel.ClearTrackedPacketIds();

                // disconnect from the client after the client gets to send it out
                m_queuedForDisconnect = true;
            }
        }

        /// <summary>
        /// Terminate the match instance by the owner.
        /// </summary>
        /// <param name="in_jsonPayload">payload data sent in JSON format. It will be relayed to other connnected players.</param>
        public void EndMatch(Dictionary<string, object> in_jsonPayload)
        {
            if (IsConnected())
            {
                if (m_mesh != null)
                {
                    // The mesh raises END_MATCH locally too, as the relay echoes it
                    string refusal = m_mesh.EndMatch(in_jsonPayload, m_clientRef.NowMs);
                    if (refusal != null && refusal.StartsWith(DirectMeshTransport.END_MATCH_TOO_BIG, StringComparison.Ordinal))
                    {
                        // Not sent: as with an oversized Send, end the connection and tell the game
                        m_mesh.SendDisconnect();
                        disconnect();
                        queueErrorEvent("Relay: EndMatch not sent: " + refusal);
                        return;
                    }
                    // Otherwise ignored, as the relay ignores END_MATCH from a non-owner
                    if (refusal != null && m_clientRef.LoggingEnabled)
                    {
                        m_clientRef.Log("Relay: EndMatch ignored: " + refusal);
                    }
                }
                else
                {
                    send(buildEndMatchRequest(in_jsonPayload));
                }

                m_endMatchRequested = true;
            }
        }

        /// <summary>
        /// IsConnected
        /// </summary>
        public bool IsConnected()
        {
            return m_bIsConnected;
        }

        /// Test hook: replaces DirectConnector as the source for Connect(DIRECT).
        internal Func<string, DirectConnection> TakeDirectConnectionForTests { get; set; }

        /// Test hook: receives a direct connection's lobby calls instead of the client.
        internal Action<ServerCall> LobbyCallsForTests { get; set; }

        /// Test hook: Connect without logging in.
        internal bool AssumeAuthenticatedForTests { get; set; }

        /// Test hook: overrides this player's RTT connection id.
        internal string CxIdForTests { get; set; }

        /// Test hook: the current direct connection, if any.
        internal DirectMeshTransport MeshForTests { get { return m_mesh; } }

        /// The running direct mesh, or null.
        internal DirectMeshTransport Mesh { get { return m_mesh; } }

        private string myCxId { get { return CxIdForTests ?? m_clientRef.RTTConnectionID; } }

        /// <summary>
        /// How this client is connecting or connected; INVALID when neither.
        /// </summary>
        public RelayConnectionType ConnectionType
        {
            get { return m_connectionType; }
        }

        public void RegisterRelayCallback(RelayCallback in_callback)
        {
            m_registeredRelayCallback = in_callback;
        }

        public void DeregisterRelayCallback()
        {
            m_registeredRelayCallback = null;
        }

        public void RegisterSystemCallback(RelaySystemCallback in_callback)
        {
            m_registeredSystemCallback = in_callback;
            // Resend the current DIRECT_STATUS next Update
            m_lastDirectStatusKey = null;
        }

        public void DeregisterSystemCallback()
        {
            m_registeredSystemCallback = null;
        }

        /// <summary>
        /// Retries peers lost to silence with this match's keys. False outside a running direct match.
        /// </summary>
        public bool ResumeDirect()
        {
            return m_mesh != null && m_mesh.Resume(m_clientRef.NowMs);
        }

        /// How long a left direct match stays resumable.
        internal const int DIRECT_RESUME_WINDOW_MS = DirectMeshTransport.RESUME_WINDOW_MS;

        /// Test hooks: resume window and keep-mapping interval in place of the defaults.
        internal int ResumeWindowMsForTests { get; set; }
        internal int KeepMappingMsForTests { get; set; }
        internal int KeepMappingsSentForTests { get; private set; }

        /// DIRECT_STATUS to the system callback; off by default.
        internal bool DirectStatusEnabled
        {
            get { return m_directStatusEnabled; }
            set
            {
                m_directStatusEnabled = value;
                m_lastDirectStatusKey = null;
            }
        }

        /// Lobby of a resumable left match, or null.
        internal string ResumableDirectLobbyId { get { return m_resumeTicket != null ? m_resumeTicket.LobbyId : null; } }

        private void keepResumeTicket(DirectMeshTransport in_mesh)
        {
            if (in_mesh.ResumeTicket == null) return;
            discardResumeTicket();
            m_resumeTicket = in_mesh.ResumeTicket;
            m_resumeTicketAtMs = m_clientRef.NowMs;
            m_resumeKeepMappingMs = m_resumeTicketAtMs;
        }

        // Drops a kept match: socket and keys
        private void discardResumeTicket()
        {
            if (m_resumeTicket == null) return;
            try { m_resumeTicket.Socket.Close(); } catch (Exception) { }
            m_resumeTicket.Session.Clear();
            m_resumeTicket = null;
        }

        // Keeps the kept socket's router mapping open while resumable
        private void keepResumeMappings()
        {
            long now = m_clientRef.NowMs;
            if (now - m_resumeKeepMappingMs < (KeepMappingMsForTests > 0 ? KeepMappingMsForTests : DirectConnector.KEEP_MAPPING_MS)) return;
            m_resumeKeepMappingMs = now;
            foreach (DirectPeer peer in m_resumeTicket.Peers)
            {
                DirectMeshTransport.SendKeepMapping(m_resumeTicket.Socket, peer.Address);
                ++KeepMappingsSentForTests;
            }
        }

        /// Snapshot for DIRECT_STATUS.
        internal DirectConnectStatus BuildDirectConnectStatus()
        {
            var status = new DirectConnectStatus();
            NatProbe probe = m_clientRef.DirectConnectProbe;
            status.Enabled = probe.Enabled;
            status.NetworkTest = probe.State.ToString();
            if (probe.LastReport != null)
            {
                status.NatMapping = probe.LastReport.Mapping;
                status.UdpWorks = probe.LastReport.Udp;
            }

            DirectMeshTransport mesh = m_mesh;
            if (mesh != null)
            {
                status.Stage = DirectConnectStatus.STAGE_CONNECTED;
                status.LobbyId = mesh.LobbyId;
                status.LastEvent = mesh.LastNote;
                status.Peers = mesh.PeerStatuses(m_clientRef.NowMs);
                return status;
            }

            DirectConnector connector = m_clientRef.DirectConnector;
            status.Stage = connector.State == DirectConnector.AttemptState.Connected
                ? DirectConnectStatus.STAGE_REACHED
                : connector.State.ToString();
            status.LobbyId = connector.LobbyId;
            status.LastEvent = connector.LastNote;
            status.MsLeft = connector.MsLeft;
            foreach (DirectPeer peer in connector.Peers)
            {
                string state = peer.Reached ? DirectPeerStatus.REACHED : DirectPeerStatus.PUNCHING;
                status.Peers.Add(new DirectPeerStatus(peer.CxId, peer.NetId, state, peer.Reached ? peer.RoundTripMs : -1, -1));
            }
            status.Peers.Sort((a, b) => a.NetId.CompareTo(b.NetId));
            return status;
        }

        // DIRECT_STATUS on change, or each second while timers move
        private void updateDirectConnectStatus()
        {
            // Opted-in games only
            if (m_registeredSystemCallback == null || !m_directStatusEnabled) return;
            long now = m_clientRef.NowMs;
            if (m_lastDirectStatusKey != null && now - m_lastDirectStatusCheckMs < DIRECT_STATUS_CHECK_MS) return;
            m_lastDirectStatusCheckMs = now;

            DirectConnectStatus status = BuildDirectConnectStatus();
            var key = new System.Text.StringBuilder();
            key.Append(status.Enabled).Append('|').Append(status.NetworkTest).Append('|').Append(status.NatMapping)
               .Append('|').Append(status.UdpWorks).Append('|').Append(status.Stage).Append('|').Append(status.LobbyId)
               .Append('|').Append(status.LastEvent);
            foreach (DirectPeerStatus peer in status.Peers) key.Append('|').Append(peer.NetId).Append(':').Append(peer.State);
            string keyText = key.ToString();

            bool timed = status.Stage == DirectConnectStatus.STAGE_GATHERING || status.Stage == DirectConnectStatus.STAGE_PUNCHING ||
                status.Stage == DirectConnectStatus.STAGE_CONNECTED;
            if (keyText == m_lastDirectStatusKey && !(timed && now - m_lastDirectStatusFireMs >= DIRECT_STATUS_REFRESH_MS)) return;
            m_lastDirectStatusKey = keyText;
            m_lastDirectStatusFireMs = now;
            queueSystemEvent(directStatusJson(status));
        }

        private string directStatusJson(DirectConnectStatus in_status)
        {
            var json = new Dictionary<string, object>();
            json[OperationParam.RelaySystemOp.Value] = ServiceOperation.RelayDirectStatus.Value;
            json[OperationParam.DirectStatusEnabled.Value] = in_status.Enabled;
            json[OperationParam.DirectStatusNetworkTest.Value] = in_status.NetworkTest;
            if (in_status.NatMapping != null) json[OperationParam.DirectStatusNatMapping.Value] = in_status.NatMapping;
            json[OperationParam.DirectStatusUdp.Value] = in_status.UdpWorks;
            json[OperationParam.DirectStatusStage.Value] = in_status.Stage;
            if (in_status.LobbyId != null) json[OperationParam.DirectStatusLobbyId.Value] = in_status.LobbyId;
            json[OperationParam.DirectStatusMsLeft.Value] = in_status.MsLeft;
            if (in_status.LastEvent != null) json[OperationParam.DirectStatusLastEvent.Value] = in_status.LastEvent;
            var peers = new List<object>();
            foreach (DirectPeerStatus peer in in_status.Peers)
            {
                var entry = new Dictionary<string, object>();
                // profileId from the cxId, as other system messages carry it
                string[] parts = peer.CxId != null ? peer.CxId.Split(':') : new string[0];
                if (parts.Length == 3) entry[OperationParam.RelaySystemProfileId.Value] = parts[1];
                entry[OperationParam.RelaySystemCxId.Value] = peer.CxId;
                entry[OperationParam.RelaySystemNetId.Value] = peer.NetId;
                entry[OperationParam.DirectStatusPeerState.Value] = peer.State;
                entry[OperationParam.DirectStatusPeerRttMs.Value] = peer.RoundTripMs;
                entry[OperationParam.DirectStatusPeerSilentMs.Value] = peer.SilentMs;
                peers.Add(entry);
            }
            json[OperationParam.DirectStatusPeers.Value] = peers;
            return m_clientRef.SerializeJson(json);
        }

        public void QueueError(string message)
        {
            queueErrorEvent(message);
        }

        public void Send(byte[] in_data, ulong in_playerMask, bool in_reliable, bool in_ordered, int in_channel)
        {
            if (!IsConnected()) return;
            if (in_data.Length > MAX_PACKETSIZE)
            {
                // Tell the other players this one is leaving, rather than let them time it out
                if (m_mesh != null) m_mesh.SendDisconnect();
                disconnect();
                queueErrorEvent("Packet too big: " + in_data.Length.ToString() + " > max " + MAX_PACKETSIZE.ToString());
                return;
            }

            if (m_mesh != null)
            {
                m_mesh.SendRelay(in_data, in_playerMask, in_reliable, in_ordered, in_channel, m_clientRef.NowMs);
                return;
            }

            // NetId
            byte[] controlByteHeader = { CL2RS_RELAY };

            // Reliable header
            ushort rh = 0;
            if (in_reliable) rh |= RELIABLE_BIT;
            if (in_ordered) rh |= ORDERED_BIT;
            rh |= (ushort)((in_channel << 12) & 0x3000);

            ulong playerMask = EncodePlayerMask(in_playerMask);

            // AckId without packet id
            ulong ackIdWithoutPacketId = (((ulong)rh << 48) & 0xFFFF000000000000) | playerMask;

            // Packet Id
            int packetId = m_channel.NextPacketId(ackIdWithoutPacketId);

            // Add packet id to the header, then encode
            rh |= (ushort)packetId;

            ushort playerMask0 = (ushort)((playerMask >> 32) & 0xFFFF);
            ushort playerMask1 = (ushort)((playerMask >> 16) & 0xFFFF);
            ushort playerMask2 = (ushort)((playerMask) & 0xFFFF);

            byte header0, header1, header2, header3, header4, header5, header6, header7;
            fromShortBE(rh, out header0, out header1);
            fromShortBE(playerMask0, out header2, out header3);
            fromShortBE(playerMask1, out header4, out header5);
            fromShortBE(playerMask2, out header6, out header7);

            byte[] ackIdData = { header0, header1, header2, header3, header4, header5, header6, header7 };

            // Rest of data
            byte[] header = concatenateByteArrays(controlByteHeader, ackIdData);
            byte[] packetData = concatenateByteArrays(header, in_data);

            send(packetData);

            // UDP, store reliable in send map
            if (in_reliable && m_connectionType == RelayConnectionType.UDP)
            {
                ulong ackId = BitConverter.ToUInt64(ackIdData, 0);
                m_channel.TrackReliable(ackId, packetData, in_channel, packetId, m_clientRef.NowMs);
            }
        }

        /// <summary>
        /// Encodes a player mask for the relay header: net id n goes to bit 47 - n, leaving the low
        /// byte for the sender's net id.
        /// </summary>
        internal static ulong EncodePlayerMask(ulong in_playerMask)
        {
            ulong playerMask = 0;
            for (int i = 0, len = (int)MAX_PLAYERS; i < len; ++i)
            {
                playerMask |= ((in_playerMask >> (MAX_PLAYERS - i - 1)) & 1) << i;
            }
            return (playerMask << 8) & 0x0000FFFFFFFFFF00;
        }

        /// <summary>
        /// 
        /// </summary>
        public void SetPingInterval(float in_interval)
        {
            m_timeSinceLastPingRequest = 0;
            m_pingInterval = (int)(in_interval * 1000);
            if (m_mesh != null) m_mesh.PingIntervalMs = m_pingInterval;
        }

        public string GetOwnerProfileId()
        {
            string[] splits = m_ownerCxId.Split(':');
            if (splits.Length != 3) return "";
            return splits[1];
        }

        public string GetProfileIdForNetId(short netId)
        {
            if (m_netIdToCxId.ContainsKey((int)netId))
            {
                string cxId = m_netIdToCxId[(int)netId];
                string[] splits = cxId.Split(':');
                if (splits.Length != 3) return null;
                return splits[1];
            }
            return null;
        }

        public short GetNetIdForProfileId(string profileId)
        {
            foreach (KeyValuePair<string, int> entry in m_cxIdToNetId)
            {
                string[] splits = entry.Key.Split(':');
                if (splits.Length != 3) continue;
                if (profileId == splits[1]) return (short)entry.Value;
            }
            return (short)INVALID_NET_ID;
        }

        public string GetOwnerCxId()
        {
            return m_ownerCxId;
        }

        public string GetCxIdForNetId(short netId)
        {
            m_netIdToCxId.TryGetValue((int)netId, out string cxId);
            return cxId;
        }

        public short GetNetIdForCxId(string cxId)
        {
            if (m_cxIdToNetId.ContainsKey(cxId))
            {
                return (short)m_cxIdToNetId[cxId];
            }
            return (short)INVALID_NET_ID;
        }

        /// <summary>
        /// Callbacks responded to on the main thread
        /// </summary>
        public void Update()
        {
            updateDirectConnectStatus();

            // A direct connection that has ended, still delivering END_MATCH
            if (m_closingMesh != null && !m_closingMesh.UpdateClosing(m_clientRef.NowMs))
            {
                keepResumeTicket(m_closingMesh);
                m_closingMesh = null;
            }
            if (m_resumeTicket != null && m_clientRef.NowMs - m_resumeTicketAtMs > (ResumeWindowMsForTests > 0 ? ResumeWindowMsForTests : DIRECT_RESUME_WINDOW_MS))
            {
                discardResumeTicket();
            }
            if (m_resumeTicket != null) keepResumeMappings();

            // The mesh polls its socket and runs its own peers, pings and resends
            if (m_mesh != null)
            {
                m_mesh.Update(m_clientRef.NowMs);
                int roundTripMs = m_mesh.RoundTripMs;
                if (roundTripMs >= 0) Ping = roundTripMs * TimeSpan.TicksPerMillisecond;
            }

            // ** Resend connect request **
            // A UDP client needs to resend that until a confirmation is received that they are connected.
            // A subsequent connection request will just be ignored if already connected.
            // Re-transmission doesn't need to be high frequency. A suitable interval could be 500ms.
            if (m_connectionType == RelayConnectionType.UDP && m_resendConnectRequest)
            {
                if (m_clientRef.NowMs - m_lastConnectResendTime > CONNECT_RESEND_INTERVAL_S * 1000L)
                {
                    send(buildConnectionRequest());
                    m_lastConnectResendTime = m_clientRef.NowMs;
                }
            }

            // Ping
            long nowMS = m_clientRef.NowMs;
            if (IsConnected())
            {
                if (m_queuedForDisconnect)
                {
                    m_queuedForDisconnect = false;
                    disconnect();
                }
                m_timeSinceLastPingRequest += (int)(nowMS - m_lastNowMS);
                m_lastNowMS = nowMS;

                if (m_timeSinceLastPingRequest >= m_pingInterval && m_mesh == null)
                {
                    m_timeSinceLastPingRequest = 0;
                    ping();
                }

                // Process reliable resends
                if (m_connectionType == RelayConnectionType.UDP)
                {
                    if (!m_channel.ProcessResends(nowMS, m_sendDelegate))
                    {
                        disconnect();
                        queueErrorEvent("Relay disconnected, too many packet lost");
                    }
                }
            }

            // Check if we timeout
            if (m_connectionType == RelayConnectionType.UDP &&
                nowMS - m_lastRecvTime > 10000)
            {
                disconnect();
                queueErrorEvent("Relay Socket Timeout");
            }

            // Perform event callbacks
            for (int i = 0; i < 10 && m_events.Count > 0; ++i) // Events can trigger other events, we want to consume as fast as possible. Add loop cap in case get stuck
            {
                List<Event> eventsCopy;
                lock (m_events)
                {
                    eventsCopy = m_events;
                    m_events = new List<Event>();
                }

                for (int j = 0; j < eventsCopy.Count; ++j)
                {
                    Event evt = eventsCopy[j];
                    switch (evt.type)
                    {
                        case EventType.SocketData:
                            m_lastRecvTime = m_clientRef.NowMs;
                            onRecv(evt.data);
                            break;
                        case EventType.SocketError:
                            disconnect();
                            queueErrorEvent(evt.message);
                            break;
                        case EventType.SocketConnected:
                            {
                                m_lastNowMS = m_clientRef.NowMs;
                                m_lastRecvTime = m_clientRef.NowMs;
                                send(buildConnectionRequest());

                                if (m_connectionType == RelayConnectionType.UDP)
                                {
                                    m_resendConnectRequest = true;
                                    m_lastConnectResendTime = m_clientRef.NowMs;
                                }
                                break;
                            }
                        case EventType.ConnectSuccess:
                            if (m_connectedSuccessCallback != null)
                            {
                                m_connectedSuccessCallback(evt.message, m_connectedObj);
                            }
                            break;
                        case EventType.ConnectFailure:
                            //When End Match is requested, then the server will close the connection
                            if (m_connectionFailureCallback != null &&
                                !m_endMatchRequested)
                            {
                                eventsCopy.Clear();
                                lock (m_events)
                                {
                                    m_events.Clear();
                                }
                                var callback = m_connectionFailureCallback;
                                var callbackObj = m_connectedObj;
                                m_connectionFailureCallback = null;
                                m_connectedObj = null;
                                callback(200, ReasonCodes.RS_ENDMATCH_REQUESTED, buildRSRequestError(evt.message), callbackObj);
                            }
                            break;
                        case EventType.MeshSystem:
                            onSystemMessage(evt.message);
                            break;
                        case EventType.MeshRelay:
                            queueRelayEvent(evt.netId, evt.data);
                            break;
                        case EventType.System:
                            if (m_registeredSystemCallback != null)
                            {
                                m_registeredSystemCallback(evt.message);
                            }
                            break;
                        case EventType.Relay:
                            if (m_registeredRelayCallback != null)
                            {
                                // Callback data without headers
                                byte[] data = new byte[evt.data.Length - 11];
                                Buffer.BlockCopy(evt.data, 11, data, 0, data.Length);
                                m_registeredRelayCallback(evt.netId, data);
                            }
                            break;
                    }
                }
            }
        }

        #region private
        /// <summary>
        /// 
        /// </summary>
        public void ping()
        {
            m_sentPingMs = m_clientRef.NowMs;
            short lastPingShort = Convert.ToInt16(Ping * 0.0001);
            byte data1, data2;
            fromShortBE(lastPingShort, out data1, out data2);

            byte[] dataArr = { data1, data2 };
            byte target = Convert.ToByte(CL2RS_PING);
            byte[] header = { target };

            byte[] destination = concatenateByteArrays(header, dataArr);
            send(destination);
        }

        private byte[] buildConnectionRequest()
        {
            Dictionary<string, object> json = new Dictionary<string, object>();
            json["cxId"] = m_clientRef.RTTConnectionID;
            json["lobbyId"] = m_connectOptions.lobbyId;
            json["passcode"] = m_connectOptions.passcode;
            json["version"] = m_clientRef.BrainCloudClientVersion;

            byte[] array = concatenateByteArrays(CONNECT_ARR, Encoding.ASCII.GetBytes(m_clientRef.SerializeJson(json)));
            return array;
        }

        private byte[] buildEndMatchRequest(Dictionary<string, object> in_jsonPayload)
        {
            byte[] array = concatenateByteArrays(ENDMATCH_ARR, Encoding.ASCII.GetBytes(m_clientRef.SerializeJson(in_jsonPayload)));
            return array;
        }

        private string buildRSRequestError(string in_statusMessage)
        {
            Dictionary<string, object> json = new Dictionary<string, object>();
            json["status"] = 403;
            json["reason_code"] = ReasonCodes.RS_CLIENT_ERROR;
            json["status_message"] = in_statusMessage;
            json["severity"] = "ERROR";

            return m_clientRef.SerializeJson(json);
        }

        private byte[] buildDisconnectRequest()
        {
            return DISCONNECT_ARR;
        }

        /// <summary>
        /// 
        /// </summary>
        private void disconnect()
        {
            m_bIsConnected = false;
            m_connectedSuccessCallback = null;
            m_connectedObj = null;
            m_resendConnectRequest = false;

            m_connectionType = RelayConnectionType.INVALID;

            m_cxIdToNetId.Clear();
            m_netIdToCxId.Clear();
            m_ownerCxId = "";
            m_netId = INVALID_NET_ID;

            m_queuedForDisconnect = false;

            m_transport?.Close();
            m_transport = null;

            if (m_mesh != null)
            {
                // If the match just ended, Update finishes delivering END_MATCH
                if (m_closingMesh != null) m_closingMesh.CloseNow();
                // Mid-match: keep what a resume needs
                DirectMeshTransport mesh = m_mesh;
                m_mesh = null;
                if (mesh.Close(m_clientRef.NowMs, true)) m_closingMesh = mesh;
                else keepResumeTicket(mesh);
            }

            // cleanup UDP stuff
            m_channel.Reset();
        }

        /// <summary>
        /// 
        /// </summary>
        private byte[] appendSizeBytes(byte[] in_data)
        {
            byte data1, data2;
            // size of data is the incoming data, plus the two that we're adding
            short sizeOfData = Convert.ToInt16(in_data.Length + SIZE_OF_LENGTH_PREFIX_BYTE_ARRAY);
            fromShortBE(sizeOfData, out data1, out data2);
            // append length prefixed, before sending off
            byte[] dataArr = { data1, data2 };
            return concatenateByteArrays(dataArr, in_data);
        }

        /// <summary>
        /// Parse Header bits associated by two bytes, 
        /// 0|reliable, 1|ordered, 2-3|channel, 4-16|packetId
        /// </summary>
        private void parseHeaderData(byte[] in_data, out bool out_reliable, out bool out_ordered, out int out_channel, out int out_packetId)
        {
            ushort reliableHeader = toShortBE(in_data);

            // read in big endian
            out_reliable = (reliableHeader & (1 << 15)/*0b1000_0000_0000_0000*/) == (1 << 15)/*0b1000_0000_0000_0000*/;
            out_ordered = (reliableHeader & (1 << 14) /*0b0100_0000_0000_0000*/) == (1 << 14)/*0b0100_0000_0000_0000*/;
            out_channel = (reliableHeader >> 12) & 0x3;
            out_packetId = reliableHeader & 0xFFF;
        }

        /// <summary>
        /// raw send of byte[]
        /// </summary>
        private bool send(byte[] in_data)
        {
            bool bMessageSent = false;
            if (m_transport == null || !m_transport.CanSend)
                return bMessageSent;
            // actually do the send
            try
            {
                byte[] data = appendSizeBytes(in_data);
                m_transport.Send(data);
                bMessageSent = true;
            }
            catch (Exception socketException)
            {
                if (m_clientRef.LoggingEnabled)
                {
                    m_clientRef.Log("send exception: " + socketException);
                }
                queueSocketErrorEvent(socketException.ToString());
            }

            return bMessageSent;
        }

        /// <summary>
        /// 
        /// </summary>
        private void startReceivingRSConnectionAsync()
        {
            bool sslEnabled = m_connectOptions.ssl;
            string host = m_connectOptions.host;
            int port = m_connectOptions.port;
            // Connecting again to a lobby whose direct connection is open: it carries on with the new callbacks
            if (m_connectionType == RelayConnectionType.DIRECT && m_mesh != null && m_mesh.LobbyId == m_connectOptions.lobbyId)
            {
                return;
            }
            // Connecting again replaces the earlier attempt and drops the events it queued
            if (m_transport != null || m_mesh != null)
            {
                m_transport?.Close();
                m_transport = null;
                if (m_mesh != null)
                {
                    // Peers have heard from it: tell them it is leaving rather than let them time it out
                    m_mesh.SendDisconnect();
                    m_mesh.CloseNow();
                    m_mesh = null;
                }
                lock (m_events)
                {
                    m_events.Clear();
                }
            }
            switch (m_connectionType)
            {
                case RelayConnectionType.DIRECT:
                    {
                        // Take over the socket, keys and peers of the lobby's direct connect attempt; no server
                        DirectConnection connection = TakeDirectConnectionForTests != null
                            ? TakeDirectConnectionForTests(m_connectOptions.lobbyId)
                            : m_clientRef.DirectConnector.TakeConnection(m_connectOptions.lobbyId);
                        if (connection == null && m_resumeTicket != null && m_resumeTicket.LobbyId == m_connectOptions.lobbyId)
                        {
                            // Resume a left match: own socket and keys, no new attempt
                            connection = m_resumeTicket;
                            m_resumeTicket = null;
                        }
                        else
                        {
                            discardResumeTicket();
                        }
                        if (connection == null)
                        {
                            m_connectionType = RelayConnectionType.INVALID;
                            queueErrorEvent("Relay: no direct connection for lobby " + (m_connectOptions.lobbyId ?? "(none)") +
                                ": the lobby's direct connect attempt did not succeed, its ROOM_READY has not arrived, or the connection was already used");
                            return;
                        }
                        initUDPConnection();
                        m_mesh = new DirectMeshTransport(connection, myCxId, this, m_clientRef, LobbyCallsForTests);
                        m_mesh.PingIntervalMs = m_pingInterval;
                        m_mesh.Start(m_clientRef.NowMs);
                        return;
                    }
                case RelayConnectionType.WEBSOCKET:
                    m_transport = new RelayWebSocketTransport(this);
                    break;
                case RelayConnectionType.TCP:
                    m_transport = new RelayTcpTransport(this);
                    break;
                case RelayConnectionType.UDP:
                    initUDPConnection();
                    m_transport = new RelayUdpTransport(this);
                    break;
                default:
                    return;
            }
            m_transport.Connect(host, port, sslEnabled);
        }

        #region IRelayTransportListener
        BrainCloudClient IRelayTransportListener.Client
        {
            get { return m_clientRef; }
        }

        bool IRelayTransportListener.IsRelayConnected
        {
            get { return m_bIsConnected; }
        }

        bool IRelayTransportListener.EndMatchRequested
        {
            get { return m_endMatchRequested; }
        }

        void IRelayTransportListener.OnTransportConnected()
        {
            queueSocketConnectedEvent();
        }

        void IRelayTransportListener.OnTransportData(byte[] data, int length)
        {
            queueSocketDataEvent(data, length);
        }

        void IRelayTransportListener.OnTransportError(string message)
        {
            queueErrorEvent(message);
        }
        #endregion

        #region IDirectMeshListener
        void IDirectMeshListener.OnMeshSystem(string in_json)
        {
            // Via the event loop, after the mesh returns, since handling it can end the connection
            var evt = new Event();
            evt.type = EventType.MeshSystem;
            evt.message = in_json;
            lock (m_events)
            {
                m_events.Add(evt);
            }
        }

        void IDirectMeshListener.OnMeshRelay(short in_netId, byte[] in_packet)
        {
            // Via the event loop too, so the game sees arrival order: a peer's CONNECT before its data
            var evt = new Event();
            evt.type = EventType.MeshRelay;
            evt.netId = in_netId;
            evt.data = in_packet;
            lock (m_events)
            {
                m_events.Add(evt);
            }
        }

        void IDirectMeshListener.OnMeshError(string in_message)
        {
            queueSocketErrorEvent(in_message);
        }
        #endregion

        private void sendRSMGAck(int rsmgPacketId)
        {
            byte[] data = new byte[3];
            data[0] = CL2RS_RSMG_ACK;

            byte data1, data2;
            fromShortBE((short)rsmgPacketId, out data1, out data2);
            data[1] = data1;
            data[2] = data2;

            send(data);
        }

        private void sendAck(byte[] in_data)
        {
            byte[] data = new byte[9];
            data[0] = CL2RS_ACK;
            Buffer.BlockCopy(in_data, 3, data, 1, 8);
            send(data);
        }

        private void onRSMG(byte[] in_data, int in_lengthOfData)
        {
            // Big-endian on the wire
            int rsmgPacketId = (in_data[3] << 8) | in_data[4];

            if (m_connectionType == RelayConnectionType.UDP)
            {
                // Send ack, always. Even if we already received it
                sendRSMGAck(rsmgPacketId);

                // If already received, we ignore
                for (int i = 0; i < m_rsmgHistory.Count; ++i)
                {
                    if (m_rsmgHistory[i] == rsmgPacketId)
                    {
#if BC_DEBUG_RELAY_LOGS_ENABLED
                        if (m_clientRef.LoggingEnabled)
                        {
                            m_clientRef.Log("Duplicated System Msg: " + rsmgPacketId.ToString());
                        }
#endif
                        return;
                    }
                }

                // Add to history
                m_rsmgHistory.Add(rsmgPacketId);

                // Crop to max history
                while (m_rsmgHistory.Count > MAX_RSMG_HISTORY)
                {
                    m_rsmgHistory.RemoveAt(0);
                }
            }

            int stringOffset = SIZE_OF_LENGTH_PREFIX_BYTE_ARRAY + CONTROL_BYTE_HEADER_LENGTH + 2; // +2 for packet id
            int stringLen = in_lengthOfData - stringOffset;
            if (stringLen == 0)
            {
                queueErrorEvent("RSMG cannot be empty");
                return;
            }

            string jsonMessage = Encoding.ASCII.GetString(in_data, stringOffset, stringLen);
            onSystemMessage(jsonMessage);
        }

        /// <summary>
        /// A system message from the relay or a direct mesh: updates net ids and owner, then calls
        /// the game's system callback.
        /// </summary>
        private void onSystemMessage(string jsonMessage)
        {
#if BC_DEBUG_RELAY_LOGS_ENABLED
            if (m_clientRef.LoggingEnabled)
            {
                m_clientRef.Log("Relay System Msg: " + jsonMessage);
            }
#endif

            Dictionary<string, object> parsedDict = (Dictionary<string, object>)JsonReader.Deserialize(jsonMessage);
            string op = parsedDict[OperationParam.RelaySystemOp.Value] as string;
            if (op == ServiceOperation.RelayConnect.Value)
            {
                int netId = (int)parsedDict[OperationParam.RelaySystemNetId.Value];
                string cxId = parsedDict[OperationParam.RelaySystemCxId.Value] as string;
                m_cxIdToNetId[cxId] = netId;
                m_netIdToCxId[netId] = cxId;
                if (cxId == myCxId && !m_bIsConnected)
                {
                    m_netId = netId;
                    m_ownerCxId = parsedDict[OperationParam.RelaySystemOwnerCxId.Value] as string;
                    m_bIsConnected = true;
                    m_lastNowMS = m_clientRef.NowMs;
                    m_resendConnectRequest = false;
                    queueConnectSuccessEvent(jsonMessage);
                }
            }
            else if (op == ServiceOperation.RelayNetId.Value)
            {
                int netId = (int)parsedDict[OperationParam.RelaySystemNetId.Value];
                string cxId = parsedDict[OperationParam.RelaySystemCxId.Value] as string;
                m_cxIdToNetId[cxId] = netId;
                m_netIdToCxId[netId] = cxId;

                int[] packetIdArray = null;

                if (parsedDict.ContainsKey(OperationParam.RelaySystemOrderedPacketIds.Value))
                {
                    packetIdArray = parsedDict[OperationParam.RelaySystemOrderedPacketIds.Value] as int[];
                }

                if (packetIdArray != null)
                {
                    for (int channelID = 0; channelID < packetIdArray.Length; channelID++)
                    {
                        int packetID = packetIdArray[channelID];
                        if (packetID != 0)
                        {
                            m_channel.SetTrackedPacketId(channelID, netId, packetID);
                            if (m_clientRef.LoggingEnabled)
                            {
                                m_clientRef.Log($"Added tracked packetId {packetID} for netID {netId} at channel {channelID}");
                            }
                        }
                    }
                }
            }
            else if (op == ServiceOperation.RelayMigrateOwner.Value)
            {
                m_ownerCxId = parsedDict[OperationParam.RelaySystemCxId.Value] as string;
            }
            else if (op == ServiceOperation.RelayDisconnect.Value)
            {
                string cxId = parsedDict[OperationParam.RelaySystemCxId.Value] as string;
                if (cxId == m_clientRef.RTTService.getRTTConnectionID())
                {
                    // We are the one that got disconnected!
                    disconnect();
                    queueErrorEvent("Disconnected by server");
                    return;
                }
            }
            else if (op == ServiceOperation.RelayEndMatch.Value)
            {
                m_endMatchRequested = true;
                disconnect();
            }

            queueSystemEvent(jsonMessage);
        }

        private void onPong()
        {
            Ping = (m_clientRef.NowMs - m_sentPingMs) * TimeSpan.TicksPerMillisecond;
#if BC_DEBUG_RELAY_LOGS_ENABLED
            if (m_clientRef.LoggingEnabled)
            {
                m_clientRef.Log("Relay LastPing: " + (Ping * 0.0001f).ToString() + "ms");
            }
#endif
        }

        /// <summary>
        /// 
        /// </summary>
        private void onRecv(byte[] in_data)
        {
            if (in_data.Length < 3) // Any packet is at least 3 bytes
            {
                queueErrorEvent("packet cannot be smaller than 3 bytes");
                return;
            }

            // Read control byte
            byte controlByte = in_data[SIZE_OF_LENGTH_PREFIX_BYTE_ARRAY];

            // Take action depending on the control byte
            if (controlByte == RS2CL_RSMG)
            {
                if (in_data.Length < 5)
                {
                    queueErrorEvent("packet cannot be smaller than 5 bytes");
                    return;
                }
                onRSMG(in_data, in_data.Length);
            }
            else if (controlByte == RS2CL_DISCONNECT)
            {
                disconnect();
                queueErrorEvent("Relay: Disconnected by server");
            }
            else if (controlByte == RS2CL_PONG)
            {
                onPong();
            }
            else if (controlByte == RS2CL_ACK)
            {
                if (in_data.Length < 11)
                {
                    queueErrorEvent("ack packet cannot be smaller than 11 bytes");
                    return;
                }
                if (m_connectionType == RelayConnectionType.UDP)
                {
                    onUDPAcknowledge(in_data);
                }
            }
            else if (controlByte == RS2CL_RELAY)
            {
                if (in_data.Length < 11)
                {
                    queueErrorEvent("Relay packets cannot be smaller than 11 bytes");
                    return;
                }
#if BC_DEBUG_RELAY_LOGS_ENABLED
                if (m_clientRef.LoggingEnabled)
                {
                    m_clientRef.Log("RELAY RECV: " + in_data.Length + " bytes, msg: " + Encoding.ASCII.GetString(in_data, 11, in_data.Length - 11));
                }
#endif
                onRelay(in_data);
            }
            else
            {
                // Invalid packet, throw error
                disconnect();
                queueErrorEvent("Relay Recv Error: Unknown control byte: " + controlByte.ToString());
            }
        }

        private void onRelay(byte[] in_data)
        {
            if (m_connectionType == RelayConnectionType.UDP)
            {
                // Ack reliables, always. An ack might have been previously dropped.
                ushort rh = (ushort)((in_data[3] << 8) | in_data[4]);
                if ((rh & RELIABLE_BIT) != 0)
                {
                    sendAck(in_data);
                }

                if (m_channel.Receive(in_data, m_queueRelayEventDelegate) == RelayReliableChannel.ReceiveOutcome.TooManyOutOfOrder)
                {
                    disconnect();
                    queueErrorEvent("Relay disconnected, too many queued out of order packets.");
                }
                return;
            }

            queueRelayEvent((short)(in_data[10] & 0xFF), in_data);
        }

        private void onUDPAcknowledge(byte[] in_data)
        {
            ulong ackId = BitConverter.ToUInt64(in_data, 3);
            m_channel.Acknowledge(ackId);

#if BC_DEBUG_RELAY_LOGS_ENABLED
            if (m_clientRef.LoggingEnabled)
            {
                m_clientRef.Log("RELAY RECV ACK: " + ackId.ToString());
            }
#endif
        }

        private void initUDPConnection()
        {
            // init packet id list
            m_channel.Reset();
            m_rsmgHistory.Clear();
        }

        private void queueConnectSuccessEvent(string jsonString)
        {
            var evt = new Event();
            evt.type = EventType.ConnectSuccess;
            evt.message = jsonString;
            lock (m_events)
            {
                m_events.Add(evt);
            }
        }

        private void queueSocketErrorEvent(string message)
        {
            var evt = new Event();
            evt.type = EventType.SocketError;
            evt.message = message;
            lock (m_events)
            {
                m_events.Add(evt);
            }
        }

        private void queueSocketConnectedEvent()
        {
            var evt = new Event();
            evt.type = EventType.SocketConnected;
            lock (m_events)
            {
                m_events.Add(evt);
            }
        }

        private void queueSocketDataEvent(byte[] in_data, int length)
        {
            var evt = new Event();
            evt.type = EventType.SocketData;
            evt.data = new byte[length];
            Buffer.BlockCopy(in_data, 0, evt.data, 0, length);
            lock (m_events)
            {
                m_events.Add(evt);
            }
        }

        private void queueErrorEvent(string message)
        {
            var evt = new Event();
            evt.type = EventType.ConnectFailure;
            evt.message = message;
            lock (m_events)
            {
                m_events.Add(evt);
            }
        }

        private void queueSystemEvent(string jsonString)
        {
            var evt = new Event();
            evt.type = EventType.System;
            evt.message = jsonString;
            lock (m_events)
            {
                m_events.Add(evt);
            }
        }

        private void queueRelayEvent(short netId, byte[] data)
        {
            var evt = new Event();
            evt.type = EventType.Relay;
            evt.netId = netId;
            evt.data = data;
            lock (m_events)
            {
                m_events.Add(evt);
            }
        }

        private byte[] concatenateByteArrays(byte[] a, byte[] b)
        {
            byte[] rv = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, rv, 0, a.Length);
            Buffer.BlockCopy(b, 0, rv, a.Length, b.Length);
            return rv;
        }

        private void fromShortBE(short number, out byte byte1, out byte byte2)
        {
            byte1 = (byte)(number >> 8);
            byte2 = (byte)(number >> 0);
        }
        private void fromShortBE(ushort number, out byte byte1, out byte byte2)
        {
            byte1 = (byte)(number >> 8);
            byte2 = (byte)(number >> 0);
        }

        private ushort toShortBE(byte[] byteArr)
        {
            var offset = SIZE_OF_LENGTH_PREFIX_BYTE_ARRAY + CONTROL_BYTE_HEADER_LENGTH;
            return (ushort)((byteArr[offset] << 8) | byteArr[offset + 1]);
        }

        private RelayConnectOptions m_connectOptions;

        private RelayConnectionType m_connectionType = RelayConnectionType.INVALID;
        private bool m_bIsConnected = false;
        private long m_lastNowMS;
        private int m_timeSinceLastPingRequest = 0;
        private int m_pingInterval = 1000; // one second
        private long m_lastRecvTime;

        private string m_ownerCxId = "";
        private Dictionary<string, int> m_cxIdToNetId = new Dictionary<string, int>();
        private Dictionary<int, string> m_netIdToCxId = new Dictionary<int, string>();
        private int m_netId = INVALID_NET_ID;

        // The connection to the relay server, and the reliability layer over it
        private IRelayTransport m_transport = null;
        private RelayReliableChannel m_channel;

        // Replaces the transport and channel above for a direct connection
        private DirectMeshTransport m_mesh = null;
        // A direct connection that has ended, still delivering END_MATCH
        private DirectMeshTransport m_closingMesh = null;
        private Func<byte[], bool> m_sendDelegate;
        private Action<short, byte[]> m_queueRelayEventDelegate;

        const int SIZE_OF_LENGTH_PREFIX_BYTE_ARRAY = 2;

        // Packet history
        private List<int> m_rsmgHistory = new List<int>();

        private bool m_queuedForDisconnect = false;
        private bool m_resendConnectRequest = false;
        private bool m_endMatchRequested = false;
        private long m_lastConnectResendTime;

        private const int CONTROL_BYTE_HEADER_LENGTH = 1;
        private const int SIZE_OF_RELIABLE_FLAGS = 2;

        public const ushort RELIABLE_BIT = 0x8000;
        public const ushort ORDERED_BIT = 0x4000;

        private BrainCloudClient m_clientRef;
        private long m_sentPingMs;
        private byte[] DISCONNECT_ARR = { CL2RS_DISCONNECT };
        private byte[] CONNECT_ARR = { CL2RS_CONNECT };
        private byte[] ENDMATCH_ARR = { CL2RS_ENDMATCH };

        // success callbacks
        private SuccessCallback m_connectedSuccessCallback = null;
        private FailureCallback m_connectionFailureCallback = null;
        private object m_connectedObj = null;

        private RelayCallback m_registeredRelayCallback = null;
        private RelaySystemCallback m_registeredSystemCallback = null;
        private string m_lastDirectStatusKey = null;
        // Left direct match, kept DIRECT_RESUME_WINDOW_MS
        private DirectConnection m_resumeTicket = null;
        private long m_resumeTicketAtMs = 0;
        private long m_resumeKeepMappingMs = 0;
        private bool m_directStatusEnabled = false;
        private long m_lastDirectStatusCheckMs = 0;
        private long m_lastDirectStatusFireMs = 0;
        // Change check interval, and refresh while timers move
        private const int DIRECT_STATUS_CHECK_MS = 100;
        private const int DIRECT_STATUS_REFRESH_MS = 1000;

        private enum EventType
        {
            SocketError,
            SocketConnected,
            SocketData,
            ConnectSuccess,
            ConnectFailure,
            Relay,
            System,
            MeshSystem,
            MeshRelay
        }

        private class Event
        {
            public EventType type;
            public string message;
            public short netId;
            public byte[] data;
        }

        private List<Event> m_events = new List<Event>();

        #endregion
    }
}

namespace BrainCloud
{
    #region public enums
    public enum RelayConnectionType
    {
        INVALID,
        WEBSOCKET,
        TCP,
        UDP,
        /// Peer to peer, without a relay server, once the lobby's direct connect attempt succeeds
        DIRECT,

        MAX
    }
    #endregion

}
