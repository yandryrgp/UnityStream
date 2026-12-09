<!doctype html>
<html lang="es">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width,initial-scale=1">
    <meta name="color-scheme" content="dark">
    <title>UnityStream · Reproductor</title>
    <style>
        :root {
            font-family: Inter,"Segoe UI",Arial,sans-serif;
            color: #edf3fa;
            background: #070b12;
            font-synthesis: none
        }

        * {
            box-sizing: border-box
        }

        html, body {
            margin: 0;
            width: 100%;
            height: 100%;
            overflow: hidden;
            background: #070b12
        }

        body {
            display: flex;
            flex-direction: column
        }

        .player {
            position: relative;
            display: flex;
            flex: 1;
            min-height: 0;
            align-items: center;
            justify-content: center;
            background: radial-gradient(ellipse at center,#111c2a 0,#070b12 72%);
            overflow: hidden
        }

        video {
            width: 100%;
            height: 100%;
            object-fit: contain;
            background: #05080d
        }

            video.camera-unavailable {
                visibility: hidden
            }

        .topbar {
            position: absolute;
            z-index: 2;
            top: 14px;
            left: 14px;
            right: 14px;
            display: flex;
            align-items: center;
            justify-content: space-between;
            gap: 12px;
            pointer-events: none
        }

        .brand, .live {
            display: flex;
            align-items: center;
            gap: 9px;
            padding: 9px 12px;
            border: 1px solid #26374a;
            border-radius: 10px;
            background: #0c1522dd;
            backdrop-filter: blur(12px);
            font-size: 12px;
            font-weight: 650;
            letter-spacing: .04em
        }

        .client-info {
            position: absolute;
            left: 50%;
            transform: translateX(-50%);
            max-width: min(65%,560px);
            overflow: hidden;
            text-overflow: ellipsis;
            white-space: nowrap;
            padding: 9px 14px;
            border: 1px solid #26374a;
            border-radius: 10px;
            background: #0c1522dd;
            backdrop-filter: blur(12px);
            font-size: 12px;
            font-weight: 700;
            letter-spacing: .035em;
            text-align: center;
            color: #e7eff8
        }

        .brand-mark {
            width: 8px;
            height: 8px;
            border-radius: 50%;
            background: #36c2a1;
            box-shadow: 0 0 12px #36c2a188
        }

        .live {
            color: #9eb0c5;
            font-weight: 500;
            letter-spacing: 0
        }

        .dot {
            width: 7px;
            height: 7px;
            border-radius: 50%;
            background: #e4a64b
        }

        .live.connected .dot {
            background: #36c2a1;
            box-shadow: 0 0 10px #36c2a188
        }

        .live.error .dot {
            background: #e47777
        }

        .overlay {
            position: absolute;
            inset: 0;
            display: flex;
            align-items: center;
            justify-content: center;
            pointer-events: none;
            padding: 24px
        }

        .play-button {
            pointer-events: auto;
            display: none;
            align-items: center;
            gap: 10px;
            padding: 15px 22px;
            border: 1px solid #39b9a7;
            border-radius: 14px;
            background: #11796d;
            color: #fff;
            font-size: 14px;
            font-weight: 700;
            box-shadow: 0 12px 36px #0008
        }

            .play-button.visible {
                display: flex
            }

            .play-button .play-icon {
                font-size: 18px;
                line-height: 1
            }

        .message {
            max-width: min(520px,90%);
            padding: 16px 20px;
            border: 1px solid #26374a;
            border-radius: 14px;
            background: #0c1522e8;
            color: #c0ccda;
            text-align: center;
            font-size: 13px;
            line-height: 1.55;
            box-shadow: 0 18px 50px #0006
        }

            .message.hidden {
                display: none
            }

        .bottom {
            position: absolute;
            z-index: 3;
            left: 12px;
            right: 12px;
            bottom: 12px;
            display: flex;
            align-items: flex-end;
            justify-content: space-between;
            gap: 9px;
            pointer-events: none
        }

        .stats {
            display: flex;
            gap: 5px;
            flex-wrap: wrap;
            max-width: 48%;
            opacity: 0;
            transform: translateY(5px);
            transition: .18s ease
        }

            .stats.visible {
                opacity: 1;
                transform: translateY(0)
            }

        .metric {
            min-width: 62px;
            padding: 6px 8px;
            border: 1px solid #26374a;
            border-radius: 8px;
            background: #0c1522e8;
            backdrop-filter: blur(12px)
        }

            .metric small {
                display: block;
                color: #7f93aa;
                font-size: 8px;
                text-transform: uppercase;
                letter-spacing: .07em
            }

            .metric strong {
                display: block;
                margin-top: 2px;
                color: #e7eff8;
                font-size: 10px;
                font-variant-numeric: tabular-nums
            }

        .actions {
            display: flex;
            align-items: center;
            justify-content: flex-end;
            gap: 5px;
            flex-wrap: wrap;
            max-width: 68%;
            pointer-events: auto
        }

        button {
            border: 1px solid #30445b;
            border-radius: 7px;
            padding: 7px 9px;
            background: #101c2b;
            color: #dce7f3;
            font: 600 10px "Segoe UI",sans-serif;
            white-space: nowrap;
            cursor: pointer;
            transition: .15s ease
        }

            button:hover:not(:disabled) {
                background: #1a2b40;
                border-color: #4c6987
            }

            button:disabled {
                opacity: .38;
                cursor: not-allowed
            }

            button.primary {
                background: #176b62;
                border-color: #238b7e;
                color: white
            }

                button.primary:hover:not(:disabled) {
                    background: #1c8175
                }

            button:focus-visible, select:focus-visible {
                outline: 2px solid #36c2a1;
                outline-offset: 2px
            }

        .camera-picker {
            display: flex;
            align-items: center;
            gap: 5px;
            padding: 4px 7px;
            border: 1px solid #30445b;
            border-radius: 7px;
            background: #101c2b;
            color: #9eb0c5;
            font: 600 9px "Segoe UI",sans-serif;
            white-space: nowrap
        }

            .camera-picker select {
                max-width: 125px;
                border: 0;
                outline: 0;
                background: transparent;
                color: #e5edf6;
                font: 600 10px "Segoe UI",sans-serif
            }

            .camera-picker option {
                background: #101c2b;
                color: #e5edf6
            }

        .transform-gizmo{position:absolute;z-index:5;width:1px;height:1px;pointer-events:none;display:block;filter:drop-shadow(0 2px 4px #000b)}.transform-gizmo[hidden]{display:none}.gizmo-move,.gizmo-rotate{position:absolute;inset:0;pointer-events:none}.axis-handle{position:absolute;width:94px;height:8px;padding:0;border:0;border-radius:8px;transform-origin:0 50%;pointer-events:auto;touch-action:none;color:#fff;font-size:10px;font-weight:900;text-shadow:0 1px 3px #000;background:currentColor;box-shadow:0 0 0 1px #0008}.axis-handle:after{content:"";position:absolute;right:-1px;top:-6px;border-left:12px solid currentColor;border-top:10px solid transparent;border-bottom:10px solid transparent}.axis-handle.axis-x{left:0;top:0;color:#ff5b57;transform:rotate(0deg)}.axis-handle.axis-y{left:0;top:0;color:#65d879;transform:rotate(-90deg)}.axis-handle.axis-z{left:0;top:0;color:#55aaff;transform:rotate(35deg)}.axis-handle{line-height:8px;text-align:right;padding-right:12px}.gizmo-center{position:absolute;left:-5px;top:-5px;width:10px;height:10px;border:2px solid white;border-radius:50%;background:#172333;pointer-events:none}.gizmo-rotate{display:none}.transform-gizmo.rotate-mode .gizmo-move{display:none}.transform-gizmo.rotate-mode .gizmo-rotate{display:block}.rotation-handle{position:absolute;width:92px;height:92px;padding:0;border:3px solid currentColor;border-radius:50%;background:transparent;pointer-events:auto;touch-action:none;font-size:10px;font-weight:900;text-shadow:0 1px 3px #000;box-shadow:0 0 0 1px #0008}.rotation-x{left:-46px;top:-46px;border-color:#ff5b57;color:#ff5b57;clip-path:inset(0 0 50% 0)}.rotation-y{left:-46px;top:-46px;border-color:#65d879;color:#65d879;clip-path:inset(0 0 0 50%)}.rotation-z{left:-46px;top:-46px;border-color:#55aaff;color:#55aaff;clip-path:inset(50% 0 0 0)}.scene-editor{position:absolute;z-index:4;top:62px;left:12px;width:min(320px,calc(100% - 24px));max-height:calc(100% - 145px);overflow:auto;padding:15px;border:1px solid #30445b;border-radius:14px;background:#0b1421f2;box-shadow:0 18px 55px #0009;backdrop-filter:blur(16px);display:none;pointer-events:auto}
        .scene-editor.visible{display:block}.editor-heading{display:flex;align-items:center;justify-content:space-between;gap:12px;margin-bottom:13px}.editor-heading h3{margin:0;font-size:12px;letter-spacing:.09em}.editor-ready{display:flex;align-items:center;gap:6px;color:#36c2a1;font-size:9px;font-weight:700;text-transform:uppercase}.editor-ready:before{content:"";width:7px;height:7px;border-radius:50%;background:currentColor;box-shadow:0 0 10px currentColor}.editor-close{padding:4px 8px;font-size:15px;line-height:1}
        .editor-section-title{margin:0 0 8px;color:#91a5bc;font-size:9px;font-weight:750;letter-spacing:.1em;text-transform:uppercase}.prefab-list{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:7px;max-height:180px;overflow:auto;margin-bottom:13px;padding:1px}.prefab-item{display:flex;align-items:center;gap:9px;min-width:0;padding:9px;border:1px solid #2a3b50;border-radius:9px;background:linear-gradient(145deg,#142235,#0e1928);color:#dce7f3;text-align:left;white-space:normal}.prefab-item:hover:not(:disabled){border-color:#4d718d;background:#192b40}.prefab-item.active{border-color:#36c2a1;background:#12352f;box-shadow:inset 0 0 0 1px #36c2a144}.prefab-icon{display:grid;place-items:center;flex:0 0 30px;width:30px;height:30px;border-radius:8px;background:#20364b;color:#8fdccc;font-size:16px}.prefab-copy{display:block;min-width:0}.prefab-name{display:block;overflow:hidden;text-overflow:ellipsis;font-size:10px;font-weight:700}.prefab-id{display:block;margin-top:3px;overflow:hidden;color:#8095ab;text-overflow:ellipsis;font-size:8px;font-weight:500}.prefab-empty{grid-column:1/-1;padding:13px;border:1px dashed #34485e;border-radius:9px;color:#8fa2b8;text-align:center;font-size:10px}
        .editor-tools{display:grid;grid-template-columns:repeat(3,1fr);gap:6px}.editor-tools button{padding:10px 5px;font-size:11px}.editor-tools button.active{border-color:#36c2a1;background:#176b62;color:white;box-shadow:inset 0 0 0 1px #36c2a144}
        .editor-rotate{margin-top:13px;padding-top:12px;border-top:1px solid #26394d}.rotate-row{display:grid;grid-template-columns:36px 1fr 1fr;align-items:center;gap:7px;margin-top:6px}.rotate-axis{color:#91a5bc;font-size:10px;font-weight:800;text-align:center}.rotate-button{padding:8px 5px;font-size:10px}.rotate-button span{color:#36c2a1;font-size:12px}
        .scene-editor-status{display:flex;align-items:flex-start;gap:8px;margin-top:11px;padding:10px;border:1px solid #26394d;border-radius:9px;background:#101c2b;color:#c0ccda;font-size:11px;line-height:1.45}.scene-editor-status:before{content:"";flex:0 0 7px;width:7px;height:7px;margin-top:4px;border-radius:50%;background:#e4a64b}.scene-editor-status.success:before{background:#36c2a1}.scene-editor-status.error:before{background:#e47777}
        .editor-help{margin:11px 0 0;color:#8fa2b8;font-size:10px;line-height:1.5}.editor-mode-hint{margin-top:8px;color:#dce7f3;font-size:10px;font-weight:600}
        .player.editor-place-mode video,.player.editor-select-mode video,.player.editor-move-mode video{cursor:crosshair}
        @media(max-width:760px){.scene-editor{top:58px;left:8px;width:min(320px,calc(100% - 16px));max-height:calc(100% - 125px)}.editor-tools button{padding:9px 3px;font-size:10px}}
        @media(max-width:760px) {
            .bottom {
                left: 8px;
                right: 8px;
                bottom: 8px;
                align-items: stretch;
                flex-direction: column;
                gap: 6px
            }

            .stats {
                max-width: 100%;
                gap: 4px
            }

            .metric {
                min-width: 56px;
                padding: 5px 7px
            }

            .actions {
                max-width: 100%;
                justify-content: center;
                gap: 4px
            }

            button {
                padding: 6px 8px;
                font-size: 9px
            }

            .camera-picker {
                padding: 4px 6px;
                font-size: 8px
            }

                .camera-picker select {
                    max-width: 105px;
                    font-size: 9px
                }

            .client-info, .live {
                font-size: 10px;
                padding: 7px 9px
            }
        }

        @media(max-width:420px) {
            .bottom {
                gap: 5px
            }

            .actions {
                display: grid;
                grid-template-columns: repeat(3,minmax(0,1fr))
            }

                .actions > * {
                    min-width: 0;
                    justify-content: center
                }

            .camera-picker select {
                max-width: 80px
            }

            button {
                padding: 6px 5px;
                font-size: 8px
            }

            .metric {
                min-width: 0;
                flex: 1
            }
        }
    </style>
</head>
<body>
    <main class="player" id="player">
        <video id="remoteVideo" autoplay playsinline></video>
        <div id="transformGizmo" class="transform-gizmo" hidden aria-label="Controles de transformación">
            <div class="gizmo-move" id="gizmoMove" aria-label="Mover por eje">
                <button type="button" class="axis-handle axis-x" data-axis="x" title="Mover en X">X</button>
                <button type="button" class="axis-handle axis-y" data-axis="y" title="Mover en Y">Y</button>
                <button type="button" class="axis-handle axis-z" data-axis="z" title="Mover en Z">Z</button>
                <span class="gizmo-center"></span>
            </div>
            <div class="gizmo-rotate" id="gizmoRotate" aria-label="Rotar por eje">
                <button type="button" class="rotation-handle rotation-x" data-axis="x" title="Rotar en X">X</button>
                <button type="button" class="rotation-handle rotation-y" data-axis="y" title="Rotar en Y">Y</button>
                <button type="button" class="rotation-handle rotation-z" data-axis="z" title="Rotar en Z">Z</button>
            </div>
        </div>
        <div class="topbar">
            <div class="client-info" id="clientInfo">UNITYSTREAM · CLIENTE</div>
            <div class="live" id="connection"><span class="dot"></span><span id="connectionText">ESPERANDO EMISOR</span></div>
        </div>
        <section class="scene-editor" id="sceneEditor" aria-label="Editor remoto de escena">
            <div class="editor-heading"><div><h3>EDITOR DE ESCENA</h3><div class="editor-ready">Unity conectado</div></div><button class="editor-close" id="editorClose" type="button" aria-label="Cerrar editor">×</button></div>
            <div class="editor-section-title">Biblioteca de prefabs</div>
            <div class="prefab-list" id="prefabList" role="listbox" aria-label="Prefabs disponibles"><div class="prefab-empty">Esperando catálogo de Unity…</div></div>
            <div class="editor-tools" role="group" aria-label="Herramientas del editor"><button id="editorPlace" class="active" type="button" disabled>＋ Colocar</button><button id="editorSelect" type="button" disabled>⌖ Seleccionar</button><button id="editorMove" type="button" disabled>↔ Mover</button></div>
            <div class="editor-mode-hint">Usa las flechas para mover y los anillos para rotar, como en Unity.</div>
            <div class="editor-mode-hint" id="editorModeHint">Modo colocar · Pulsa una superficie en la imagen.</div>
            <div class="scene-editor-status" id="editorStatus" role="status" aria-live="polite">Conecta con Unity para habilitar el editor.</div>
            <p class="editor-help">Los objetos creados aquí son temporales durante la sesión. Para seleccionar o mover, pulsa un objeto que hayas colocado con este editor.</p>
        </section>
        <div class="overlay"><div style="display:flex;flex-direction:column;align-items:center;gap:14px"><div class="message" id="message">Esperando al emisor Unity…</div><button id="playButton" class="play-button" type="button"><span class="play-icon">▶</span> REPRODUCIR VÍDEO</button></div></div>
        <div class="bottom">
            <div class="stats" id="stats">
                <div class="metric"><small>FPS</small><strong id="fps">—</strong></div>
                <div class="metric"><small>Bitrate</small><strong id="bitrate">—</strong></div>
                <div class="metric"><small>Resolución</small><strong id="resolution">—</strong></div>
                <div class="metric"><small>Pérdida</small><strong id="loss">—</strong></div>
                <div class="metric"><small>RTT</small><strong id="rtt">—</strong></div>
            </div>
            <div class="actions">
                <label class="camera-picker">
                    CALIDAD
                    <select id="qualitySelect" disabled><option value="Performance">Performance</option><option value="Balanced">Balanced</option><option value="Quality">Quality</option></select>
                </label>
                <label class="camera-picker">
                    CÁMARA
                    <select id="cameraSelect" disabled><option value="">Cargando cámaras…</option></select>
                </label>
                <button id="editorToggle" type="button" disabled hidden>Editor escena</button>
                <button id="statsButton" type="button">Estadísticas</button>
                <button id="fitButton" type="button">Ajustar</button>
                <button id="fullscreenButton" class="primary" type="button">Ampliar</button>
            </div>
        </div>
    </main>
    <script>
        (() => {
            const deviceId = new URLSearchParams(location.search).get("deviceId");
            const message = document.getElementById("message"), video = document.getElementById("remoteVideo"), playButton = document.getElementById("playButton");
            const connection = document.getElementById("connection"), connectionText = document.getElementById("connectionText");
            const statsPanel = document.getElementById("stats"), cameraSelect = document.getElementById("cameraSelect"), qualitySelect = document.getElementById("qualitySelect"), fullscreenButton = document.getElementById("fullscreenButton");
            let socket = null, peer = null, publisherId = null, sceneControl = null, editorCheckTimer = null, editorReady = false, pendingIce = [], statsTimer = null, lastStats = null, fitMode = "contain", lastNetworkReport = 0, lastNetworkLost = null, lastNetworkReceived = null, parentClientCount = null, streamActive = true;
            const report = (text, state = "waiting") => {
                message.textContent = text; message.classList.toggle("hidden", state === "connected"); try { if (window.parent !== window) window.parent.postMessage({ type: "unitystream:viewer-status", state, message: text }, location.origin); } catch { }
                connection.className = "live " + (state === "connected" ? "connected" : state === "error" ? "error" : "");
                connectionText.textContent = state === "connected" ? "TRANSMITIENDO" : state === "error" ? "SIN CONEXIÓN" : state === "paused" ? "EN PAUSA" : state === "camera_unavailable" ? "VIDEO DETENIDO" : "CONECTANDO";
                try { window.chrome?.webview?.postMessage(text); } catch { }
            };
            const showPlayButton = () => playButton.classList.add("visible");
            const hidePlayButton = () => playButton.classList.remove("visible");
            const tryPlayVideo = async () => {
                if (!video.srcObject) return;
                try { await video.play(); hidePlayButton(); report("Vídeo reproduciéndose.", "connected"); }
                catch { showPlayButton(); report("Vídeo recibido. Pulsa REPRODUCIR VÍDEO para comenzar.", "connected"); }
            };
            const send = data => { if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(data)); };
            const resetMetrics = () => { lastStats = null; for (const id of ["fps", "bitrate", "resolution", "loss", "rtt"]) document.getElementById(id).textContent = "—"; };
            const stopStats = () => { if (statsTimer !== null) { clearInterval(statsTimer); statsTimer = null; } resetMetrics(); };
            const closePeer = () => {
                stopStats();
                if (peer) { peer.onicecandidate = null; peer.ontrack = null; peer.onconnectionstatechange = null; peer.oniceconnectionstatechange = null; peer.ondatachannel = null; peer.close(); peer = null; }
                sceneControl = null; setEditorEnabled(false);
                pendingIce = []; video.srcObject = null; lastNetworkLost = null; lastNetworkReceived = null; lastNetworkReport = 0;
            };
            const flushIce = async () => { if (!peer?.remoteDescription) return; for (const candidate of pendingIce.splice(0)) await peer.addIceCandidate(candidate); };
            const editorPanel = document.getElementById("sceneEditor"), prefabList = document.getElementById("prefabList"), editorStatus = document.getElementById("editorStatus");
            let selectedPrefabId = ""; let selectedObjectScreen = null; const transformGizmo = document.getElementById("transformGizmo");
            const editorButtons = ["editorPlace","editorSelect","editorMove"].map(id => document.getElementById(id));
            const editorToggle = document.getElementById("editorToggle");
            const setEditorEnabled = enabled => { editorReady = !!enabled; clearTimeout(editorCheckTimer); editorCheckTimer = null; editorButtons.forEach(b => b.disabled = !editorReady); prefabList.querySelectorAll(".prefab-item").forEach(b => b.disabled = !editorReady); transformGizmo.hidden = !editorReady || !selectedObjectScreen; editorToggle.disabled = !editorReady; editorToggle.hidden = !editorReady; editorToggle.textContent = editorPanel.classList.contains("visible") ? "Cerrar editor" : "Editor escena"; if (!editorReady) { editorPanel.classList.remove("visible"); editorToggle.textContent = "Editor escena"; } };
            const setEditorStatus = (text, state = "") => { editorStatus.textContent = text; editorStatus.className = "scene-editor-status" + (state ? " " + state : ""); };
            const sendEditor = data => { if ((!editorReady && data.type !== "editor.list") || !sceneControl || sceneControl.readyState !== "open") { setEditorStatus("La conexión del editor se perdió. Espera a que Unity vuelva a estar disponible.", "error"); setEditorEnabled(false); return false; } sceneControl.send(JSON.stringify(data)); setEditorStatus("Enviando operación a Unity…"); return true; };
            let editorMode = "place";
            const modeHint = document.getElementById("editorModeHint");
            const setEditorMode = mode => { editorMode = mode; editorButtons.forEach(b => b.classList.toggle("active", b.id === "editor" + mode[0].toUpperCase() + mode.slice(1))); document.getElementById("player").className = "player editor-" + mode + "-mode"; modeHint.textContent = mode === "place" ? "Modo colocar · Pulsa una superficie en la imagen." : mode === "select" ? "Modo seleccionar · Pulsa un objeto creado por el editor." : "Modo mover · Selecciona un objeto y pulsa su nueva ubicación."; setEditorStatus(mode === "place" ? "Elige un prefab y haz clic en el terreno." : mode === "select" ? "Haz clic sobre un objeto editable para seleccionarlo." : "Haz clic en el terreno para mover el objeto seleccionado."); };
            editorButtons[0].addEventListener("click", () => { placeGizmo(); setEditorMode("place"); }); editorButtons[1].addEventListener("click", () => { placeGizmo(); setEditorMode("select"); }); editorButtons[2].addEventListener("click", () => setEditorMode("move"));
            const rotateModeButton = document.createElement("button"); rotateModeButton.type="button"; rotateModeButton.id="editorRotate"; rotateModeButton.textContent="⟳ Rotar"; rotateModeButton.disabled=true; document.getElementById("editorMove").after(rotateModeButton); editorButtons.push(rotateModeButton); rotateModeButton.addEventListener("click",()=>setEditorMode("rotate"));
            prefabList.addEventListener("click", event => { const item = event.target.closest(".prefab-item"); if (!item || item.disabled) return; selectedPrefabId = item.dataset.prefabId; prefabList.querySelectorAll(".prefab-item").forEach(b => { const active = b === item; b.classList.toggle("active", active); b.setAttribute("aria-selected", String(active)); }); setEditorMode("place"); });
            const placeGizmo = (x, y) => { selectedObjectScreen = Number.isFinite(x) && Number.isFinite(y) ? {x,y} : null; if (!selectedObjectScreen || !editorReady || !editorPanel.classList.contains("visible") || editorMode === "place" || editorMode === "select") { transformGizmo.hidden = true; return; } const r=video.getBoundingClientRect(); transformGizmo.style.left=(r.left+x*r.width)+"px"; transformGizmo.style.top=(r.top+(1-y)*r.height)+"px"; transformGizmo.hidden=false; transformGizmo.classList.toggle("rotate-mode",editorMode==="rotate"); };
            document.getElementById("editorToggle").addEventListener("click", () => { const open = !editorPanel.classList.contains("visible"); editorPanel.classList.toggle("visible", open); editorToggle.textContent = open ? "Cerrar editor" : "Editor escena"; if (open) setEditorMode(editorMode); });
            document.getElementById("editorClose").addEventListener("click", () => { editorPanel.classList.remove("visible"); editorToggle.textContent = "Editor escena"; });
            const videoPoint = event => { const r=video.getBoundingClientRect(); if(!video.videoWidth||!video.videoHeight)return null; const scale=(fitMode==="cover"?Math.max:Math.min)(r.width/video.videoWidth,r.height/video.videoHeight),w=video.videoWidth*scale,h=video.videoHeight*scale,l=r.left+(r.width-w)/2,t=r.top+(r.height-h)/2,x=(event.clientX-l)/w,y=1-(event.clientY-t)/h; return x<0||x>1||y<0||y>1?null:{x,y}; };
            video.addEventListener("click", event => { if(!sceneControl||sceneControl.readyState!=="open"||!editorPanel.classList.contains("visible"))return; const p=videoPoint(event); if(!p){editorStatus.textContent="Pulsa dentro de la imagen.";return;} if(editorMode==="place"){if(!selectedPrefabId){setEditorStatus("Selecciona un prefab de la biblioteca antes de colocarlo.", "error");return;}sendEditor({type:"object.place",prefabId:selectedPrefabId,x:p.x,y:p.y});}else if(editorMode==="select")sendEditor({type:"object.select",x:p.x,y:p.y}); });
            let gizmoDrag=null; const gizmoPointerDown=e=>{const handle=e.target.closest("[data-axis]");if(!handle||transformGizmo.hidden)return;e.preventDefault();e.stopPropagation();const axis=handle.dataset.axis;const isRotate=handle.classList.contains("rotation-handle");gizmoDrag={axis,isRotate,lastAngle:Math.atan2(e.clientY-parseFloat(transformGizmo.style.top),e.clientX-parseFloat(transformGizmo.style.left))*180/Math.PI};handle.setPointerCapture?.(e.pointerId);};
            transformGizmo.addEventListener("pointerdown",gizmoPointerDown);window.addEventListener("pointermove",e=>{if(!gizmoDrag)return;const r=video.getBoundingClientRect();const x=(e.clientX-r.left)/r.width,y=1-(e.clientY-r.top)/r.height;if(gizmoDrag.isRotate){const angle=Math.atan2(e.clientY-parseFloat(transformGizmo.style.top),e.clientX-parseFloat(transformGizmo.style.left))*180/Math.PI;let delta=angle-gizmoDrag.lastAngle;if(delta>180)delta-=360;if(delta<-180)delta+=360;gizmoDrag.lastAngle=angle;if(Math.abs(delta)>.2)sendEditor({type:"object.rotate",axis:gizmoDrag.axis,degrees:delta});}else if(x>=0&&x<=1&&y>=0&&y<=1)sendEditor({type:"object.move",axis:gizmoDrag.axis,x,y});});window.addEventListener("pointerup",()=>gizmoDrag=null);
            const createPeer = () => {
                closePeer(); peer = new RTCPeerConnection({ iceServers: [] });
                peer.ondatachannel = event => {
                    if(event.channel.label!=="unitystream-scene-control"){event.channel.close();return;}
                    sceneControl=event.channel;
                    sceneControl.onopen=()=>{setEditorEnabled(false);setEditorStatus("Verificando el componente de edición en Unity…");sendEditor({type:"editor.list"});editorCheckTimer=setTimeout(()=>{if(!editorReady){setEditorStatus("El editor no respondió. Comprueba que UnityStreamRemoteSceneEditor esté activo en la escena y vuelve a conectar.", "error");}},4500);};
                    sceneControl.onclose=()=>{setEditorEnabled(false);setEditorStatus("Se perdió el canal de edición. Esperando reconexión.", "error");};
                    sceneControl.onerror=()=>{setEditorEnabled(false);setEditorStatus("Error en el canal de edición.", "error");};
                    sceneControl.onmessage=e=>{let d;try{d=JSON.parse(e.data)}catch{return;}
                        if(d.type==="editor.prefabs"){setEditorEnabled(true);prefabList.replaceChildren();selectedPrefabId="";if(d.items?.length){(d.items||[]).forEach((item,index)=>{const button=document.createElement("button");button.type="button";button.className="prefab-item";button.dataset.prefabId=item.id;button.disabled=!editorReady;button.setAttribute("role","option");button.setAttribute("aria-selected","false");button.innerHTML='<span class="prefab-icon" aria-hidden="true">⬡</span><span class="prefab-copy"><span class="prefab-name"></span><span class="prefab-id"></span></span>';button.querySelector(".prefab-name").textContent=item.name||"Prefab";button.querySelector(".prefab-id").textContent=item.id;prefabList.appendChild(button);if(index===0)button.click();});}else{const empty=document.createElement("div");empty.className="prefab-empty";empty.textContent="No hay prefabs permitidos. Añádelos en UnityStreamRemoteSceneEditor.";prefabList.appendChild(empty);}setEditorStatus(d.items?.length?"Editor listo. Selecciona una superficie para colocar el prefab.":"Editor activo, pero no hay prefabs permitidos.",d.items?.length?"success":"");}
                        else if(d.type?.startsWith("object.")){if(d.success&&d.screenX>=0&&d.screenX<=1&&d.screenY>=0&&d.screenY<=1)placeGizmo(d.screenX,d.screenY);else if(d.type==="object.selected"&&!d.success){selectedObjectScreen=null;transformGizmo.hidden=true;}setEditorStatus(d.message||(d.success?"Operación completada.":"No se pudo completar."),d.success?"success":"error");}
                    };
                };
                peer.ontrack = event => {
                    video.srcObject = event.streams[0] || new MediaStream([event.track]);
                    if (!streamActive) { stopStats(); video.pause(); report("Transmisión pausada por este espectador.", "paused"); return; }
                    report("Vídeo recibido. Iniciando reproducción…", "connected");
                    tryPlayVideo();
                    startStats();
                };
                peer.onicecandidate = event => {
                    if (event.candidate && publisherId) send({ type: "ice", targetId: publisherId, candidate: event.candidate.candidate, sdpMid: event.candidate.sdpMid, sdpMLineIndex: event.candidate.sdpMLineIndex });
                };
                peer.onconnectionstatechange = () => {
                    if (!peer) return;
                    if (peer.connectionState === "connected") report("Conexión WebRTC establecida.", "connected");
                    else if (peer.connectionState === "failed" || peer.connectionState === "closed") report("La conexión WebRTC terminó. Reconecta el visor.", "error");
                    else if (peer.connectionState === "disconnected") report("Conexión interrumpida. Esperando recuperación…", "waiting");
                };
                peer.oniceconnectionstatechange = () => {
                    if (peer && peer.iceConnectionState === "failed") report("No se pudo establecer la conexión de medios.", "error");
                };
            };
            const getClientName = () => {
                const name = document.getElementById("clientInfo").textContent.trim();

                return name && name !== "UNITYSTREAM · CLIENTE"
                    ? name
                    : "Cliente";
            };
            const startStats = () => {
                stopStats();
                statsTimer = setInterval(async () => {
                    if (document.hidden) return;
                    const currentPeer = peer; if (!currentPeer || currentPeer.connectionState === "closed") return;
                    try {
                        const reportSet = await currentPeer.getStats();
                        let inbound = null, pair = null;
                        reportSet.forEach(stat => {
                            if (stat.type === "inbound-rtp" && stat.kind === "video" && !stat.isRemote) inbound = stat;
                            if (stat.type === "candidate-pair" && stat.state === "succeeded" && stat.nominated) pair = stat;
                        });
                        if (!inbound) return;
                        const now = performance.now(), bytes = inbound.bytesReceived || 0;
                        let rate = 0;
                        if (lastStats && now > lastStats.time) rate = Math.max(0, (bytes - lastStats.bytes) * 8 / ((now - lastStats.time) * 1000));
                        lastStats = { time: now, bytes };
                        document.getElementById("fps").textContent = (inbound.framesPerSecond ?? 0).toFixed(0);
                        document.getElementById("bitrate").textContent = rate >= 1000 ? (rate / 1000).toFixed(1) + " Mbps" : Math.round(rate) + " Kbps";
                        document.getElementById("resolution").textContent = (inbound.frameWidth || video.videoWidth || 0) + " × " + (inbound.frameHeight || video.videoHeight || 0);
                        const lost = inbound.packetsLost || 0, received = inbound.packetsReceived || 0, total = lost + received;
                        document.getElementById("loss").textContent = total ? ((lost / total) * 100).toFixed(2) + "%" : "0%";
                        const rttMs = pair?.currentRoundTripTime != null ? pair.currentRoundTripTime * 1000 : 0;
                        const lossPercent = total ? (lost / total) * 100 : 0;
                        document.getElementById("rtt").textContent = rttMs ? Math.round(rttMs) + " ms" : "—";
                        if (publisherId && now - lastNetworkReport >= 5000) {
                            if (lastNetworkLost !== null && lastNetworkReceived !== null) {
                                const intervalLost = Math.max(0, lost - lastNetworkLost);
                                const intervalReceived = Math.max(0, received - lastNetworkReceived);
                                const intervalTotal = intervalLost + intervalReceived;
                                const intervalLoss = intervalTotal ? (intervalLost / intervalTotal) * 100 : 0;
                                send({ type: "network_quality", targetId: publisherId, rttMs, lossPercent: intervalLoss });
                            }
                            lastNetworkLost = lost; lastNetworkReceived = received; lastNetworkReport = now;
                        }
                    } catch { }
                }, 2000);
            };
            playButton.addEventListener("click", tryPlayVideo);
            video.addEventListener("playing", hidePlayButton);
            video.addEventListener("waiting", () => { if (video.srcObject) showPlayButton(); });
            cameraSelect.addEventListener("change", () => {
                if (!cameraSelect.value || !publisherId) return;
                send({ type: "select_camera", targetId: publisherId, cameraId: cameraSelect.value });
            });
            qualitySelect.addEventListener("change", () => {
                if (!publisherId) return;
                send({ type: "set_quality", targetId: publisherId, quality: qualitySelect.value });
            });
            document.getElementById("statsButton").addEventListener("click", () => statsPanel.classList.toggle("visible"));
            document.getElementById("fitButton").addEventListener("click", () => {
                fitMode = fitMode === "contain" ? "cover" : "contain"; video.style.objectFit = fitMode;
                document.getElementById("fitButton").textContent = fitMode === "contain" ? "Ajustar" : "Rellenar";
            });

            window.addEventListener("message", event => {
                if (window.parent === window || event.origin !== location.origin || event.source !== window.parent) return;
                if (event.data?.type === "unitystream:stream-state") {
                    const nextActive = event.data.active !== false;
                    if (nextActive === streamActive) return;
                    streamActive = nextActive;
                    if (!publisherId) return;
                    send({ type: streamActive ? "resume_stream" : "pause_stream", targetId: publisherId });
                    if (!streamActive) { stopStats(); video.pause(); report("Transmisión pausada por este espectador. La vista múltiple puede reanudarla.", "paused"); }
                    else { report("Reanudando recepción de vídeo…", "waiting"); if (video.srcObject) { tryPlayVideo(); startStats(); } }
                    return;
                }
                if (event.data?.type !== "unitystream:client-count") return;
                const count = Number(event.data.count);
                if (!Number.isFinite(count)) return;
                parentClientCount = count;
                fullscreenButton.disabled = count <= 1;
                fullscreenButton.title = count <= 1 ? "Disponible cuando haya más de un cliente conectado" : "Ampliar / restaurar";
            });
            window.addEventListener("message", event => {
                if (window.parent === window || event.origin !== location.origin || event.source !== window.parent) return;
                if (event.data?.type === "unitystream:focus-state") fullscreenButton.textContent = event.data.focused ? "Restaurar" : "Ampliar";
                if (event.data?.type === "unitystream:client-info") {
                    document.getElementById("clientInfo").textContent = event.data.name || "UNITYSTREAM · CLIENTE";
                }
            });
            document.getElementById("fullscreenButton").addEventListener("click", async () => {
                try {
                    if (window.parent !== window) { window.parent.postMessage({ type: "unitystream:focus-view" }, location.origin); return; }
                    if (!document.fullscreenElement) await document.documentElement.requestFullscreen(); else await document.exitFullscreen();
                } catch (error) { report("El navegador no permitió activar pantalla completa: " + error.message, "error"); }
            });
            document.addEventListener("fullscreenchange", () => { if (window.parent === window) fullscreenButton.textContent = document.fullscreenElement ? "Restaurar" : "Ampliar"; });
            if (!deviceId) { report("Error: falta el identificador del dispositivo.", "error"); return; }
            const scheme = location.protocol === "https:" ? "wss:" : "ws:";
            let reconnectTimer = null, reconnectAttempts = 0, manualClose = false;
            const connectSignaling = () => {
                if (manualClose) return;
                clearTimeout(reconnectTimer);
                socket = new WebSocket(scheme + "//" + location.host + "/ws/signaling?role=viewer&deviceId=" + encodeURIComponent(deviceId));
                socket.onopen = () => { reconnectAttempts = 0; report("Señalización conectada. Esperando emisor Unity…"); };
                socket.onclose = () => {
                    publisherId = null; qualitySelect.disabled = true; cameraSelect.disabled = true;
                    report("Señalización desconectada. Reconectando automáticamente…", "waiting"); closePeer();
                    if (!manualClose) {
                        const delay = Math.min(1000 * Math.pow(2, reconnectAttempts), 15000);
                        reconnectAttempts = Math.min(reconnectAttempts + 1, 5);
                        reconnectTimer = setTimeout(connectSignaling, delay);
                    }
                };
                socket.onerror = () => report("No se pudo conectar al servidor de señalización. Reintentando…", "waiting");
                socket.onmessage = async event => {
                    let data; try { data = JSON.parse(event.data); } catch { return; }
                    try {
                        if (data.type === "hello") report("Conectado. Esperando al emisor Unity…");
                        else if (data.type === "publisher_connected") {
                            publisherId = data.publisherId;

                            const clientName = getClientName();

                            report(`Emisor conectado: ${clientName}. Negociando vídeo…`);
                        }
                        else if (data.type === "waiting_for_publisher") report("El emisor aún no está conectado.");
                        else if (data.type === "offer") {
                            publisherId = data.from; createPeer(); await peer.setRemoteDescription({ type: "offer", sdp: data.sdp }); await flushIce();
                            const answer = await peer.createAnswer(); await peer.setLocalDescription(answer);
                            send({ type: "answer", targetId: publisherId, sdp: peer.localDescription.sdp }); if (!streamActive) send({ type: "pause_stream", targetId: publisherId }); report(streamActive ? "Oferta recibida. Configurando reproducción…" : "Vídeo pausado para este espectador.", "waiting");
                        } else if (data.type === "ice") {
                            const candidate = { candidate: data.candidate, sdpMid: data.sdpMid, sdpMLineIndex: data.sdpMLineIndex };
                            if (peer?.remoteDescription) await peer.addIceCandidate(candidate); else pendingIce.push(candidate);
                        } else if (data.type === "camera_catalog") {
                            const cameras = Array.isArray(data.cameras) ? data.cameras : [];
                            cameraSelect.replaceChildren();
                            cameras.forEach(camera => {
                                const option = document.createElement("option");
                                option.value = camera.id; option.textContent = camera.name || camera.id;
                                cameraSelect.appendChild(option);
                            });
                            cameraSelect.disabled = cameras.length === 0;
                            qualitySelect.disabled = false;
                            if (data.quality) qualitySelect.value = data.quality;
                            if (data.cameraId) cameraSelect.value = data.cameraId;
                            if (cameras.length === 0) { const option = document.createElement("option"); option.textContent = "Sin cámaras disponibles"; cameraSelect.appendChild(option); }
                        } else if (data.type === "camera_unavailable") {
                            video.classList.add("camera-unavailable");
                            stopStats(); video.pause(); hidePlayButton();
                            report(data.message || "La transmisión de vídeo se detuvo porque la cámara dejó de estar activa. Esperando que vuelva a estar disponible…", "camera_unavailable");
                        } else if (data.type === "camera_available") {
                            if (data.cameraId) cameraSelect.value = data.cameraId;
                            video.classList.remove("camera-unavailable");
                            if (streamActive) {
                                report(data.message || "La cámara volvió a estar activa. Reanudando transmisión…", "waiting");
                                if (video.srcObject) { tryPlayVideo(); startStats(); }
                            }
                        } else if (data.type === "camera_selected") {
                            if (data.cameraId) cameraSelect.value = data.cameraId;
                        } else if (data.type === "quality_updated") {
                            if (data.quality) qualitySelect.value = data.quality;
                            report("Calidad de transmisión aplicada: " + (data.quality || qualitySelect.value) + ".", "connected");
                        } else if (data.type === "viewer_rejected") {
                            qualitySelect.disabled = true; cameraSelect.disabled = true; publisherId = null; closePeer(); report(data.message || "El emisor no admite más espectadores.", "error");
                        } else if (data.type === "viewer_error") {
                            qualitySelect.disabled = true; cameraSelect.disabled = true; publisherId = null; closePeer(); report(data.message || "No se pudo recuperar la conexión WebRTC.", "error");
                        } else if (data.type === "camera_error") {
                            report("No se pudo cambiar la cámara: " + (data.message || "error desconocido"), "error");
                        } else if (data.type === "publisher_disconnected") {
                            const clientName = getClientName();

                            publisherId = null;
                            qualitySelect.disabled = true;
                            cameraSelect.disabled = true;

                            closePeer();

                            report(`El emisor ${clientName} se desconectó. Esperando reconexión…`);
                        }
                        else if (data.type === "error") report("Error de señalización: " + (data.message || "desconocido"), "error");
                    } catch (error) { report("Error WebRTC: " + error.message, "error"); }
                };
            };
            window.addEventListener("beforeunload", () => { manualClose = true; clearTimeout(reconnectTimer); closePeer(); socket?.close(); });
            connectSignaling();
        })();
    </script>
</body>
</html>