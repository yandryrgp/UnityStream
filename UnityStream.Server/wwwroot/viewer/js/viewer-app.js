/* Streaming Unity Viewer — lógica de sesión, WebRTC, grabación y editor remoto.
 * Mantener aquí únicamente el comportamiento de la pantalla de transmisión.
 */
(() => {
    // ── Estado de sesión y referencias a elementos de la página ───────────
    const deviceId = new URLSearchParams(location.search).get("deviceId");
    let topViewAvailable = false;
    const pendingAuxiliaryTracks=new Map();
    let topViewTrackMid=-1,previewTrackMid=-1;
    let topViewVisible = false;
    let editorReturnMapMode = "compact";
    let previewAvailable = false;
    let previewVisible = false;
    const message = document.getElementById("message"), video = document.getElementById("remoteVideo"), topViewVideo = document.getElementById("topViewVideo"), previewVideo = document.getElementById("previewVideo"), previewPanel = document.getElementById("objectPerspectivePreview"), previewStatus = document.getElementById("previewStatus"), topViewPanel = document.getElementById("topViewPanel"), playButton = document.getElementById("playButton");
    const topViewSymbolsCanvas=document.getElementById("topViewSymbols");
    const topViewSymbolsContext=topViewSymbolsCanvas?.getContext("2d");
    const topViewSymbolImages=new Map();
    let currentTopViewSymbols=[];
    function renderTopViewSymbols(items){
        currentTopViewSymbols=Array.isArray(items)?items:[];
        if(!topViewSymbolsCanvas||!topViewSymbolsContext)return;
        const rect=topViewSymbolsCanvas.getBoundingClientRect();
        const width=Math.max(1,Math.round(rect.width)),height=Math.max(1,Math.round(rect.height));
        const dpr=Math.min(window.devicePixelRatio||1,2);
        if(topViewSymbolsCanvas.width!==Math.round(width*dpr)||topViewSymbolsCanvas.height!==Math.round(height*dpr)){
            topViewSymbolsCanvas.width=Math.round(width*dpr);topViewSymbolsCanvas.height=Math.round(height*dpr);
        }
        topViewSymbolsContext.setTransform(dpr,0,0,dpr,0,0);
        topViewSymbolsContext.clearRect(0,0,width,height);
        for(const item of currentTopViewSymbols){
            if(!item||!Number.isFinite(item.x)||!Number.isFinite(item.y)||!item.iconId)continue;
            const icon=topViewSymbolImages.get(item.iconId);
            if(!icon)continue;
            if(!icon.complete||!icon.naturalWidth)continue;
            const size=Math.max(12,Math.min(64,Number(item.size)||28)),x=item.x*width,y=item.y*height;
            topViewSymbolsContext.drawImage(icon,x-size/2,y-size/2,size,size);
            if(item.label){
                topViewSymbolsContext.font="600 10px Inter, Segoe UI, sans-serif";
                topViewSymbolsContext.textAlign="center";topViewSymbolsContext.textBaseline="top";
                topViewSymbolsContext.lineWidth=3;topViewSymbolsContext.strokeStyle="rgba(5,10,18,.9)";
                topViewSymbolsContext.strokeText(String(item.label),x,y+size/2+2);
                topViewSymbolsContext.fillStyle="#f3f7fc";topViewSymbolsContext.fillText(String(item.label),x,y+size/2+2);
            }
        }
    }
    window.addEventListener("resize",()=>renderTopViewSymbols(currentTopViewSymbols));
    const connection = document.getElementById("connection"), connectionText = document.getElementById("connectionText");
    const statsPanel = document.getElementById("stats"), cameraSelect = document.getElementById("cameraSelect"), qualitySelect = document.getElementById("qualitySelect"), fullscreenButton = document.getElementById("fullscreenButton");
    let socket = null, peer = null, publisherId = null, sceneControl = null, editorCheckTimer = null, editorReady = false, viewerCanEdit = false, pendingIce = [], statsTimer = null, lastStats = null, fitMode = "contain", lastNetworkReport = 0, lastNetworkLost = null, lastNetworkReceived = null, streamActive = true, receivedVideoTracks = 0, parentClientCount = 1, parentFocused = false;
    // Grabación aislada: captura la salida del elemento de vídeo, no las pistas WebRTC.
    // Así MediaRecorder no clona, detiene, pausa ni sustituye la transmisión original.
    const recordToggle=document.getElementById("recordToggle"),
        recordingsOpen=document.getElementById("recordingsOpen"),
        recordingPanel=document.getElementById("recordingPanel"),
        recordingsClose=document.getElementById("recordingsClose"),
        recordingPlayback=document.getElementById("recordingPlayback"),
        recordingsList=document.getElementById("recordingsList"),
        recordingStorageStatus=document.getElementById("recordingStorageStatus");
    
    let mediaRecorder=null;
    let recordingChunks=[];
    let recordingStartedAt=0;
    let recordingCaptureStream=null;
    let recordingObjectUrl=null;
    let recordingState="idle";
    
    // ── Almacenamiento local de grabaciones (IndexedDB) ───────────────────
    const openRecordingDb=()=>new Promise((resolve,reject)=>{
        const request=indexedDB.open("UnityStreamRecordings",1);
        request.onupgradeneeded=()=>{
            const db=request.result;
            if(!db.objectStoreNames.contains("sessions"))db.createObjectStore("sessions",{keyPath:"id"});
        };
        request.onsuccess=()=>resolve(request.result);
        request.onerror=()=>reject(request.error);
    });
    
    const safeRecordingName=value=>(String(value||"").normalize("NFKD").replace(/[\\u0300-\\u036f]/g,"").replace(/[^a-zA-Z0-9_-]+/g,"_").replace(/^_+|_+$/g,"").slice(0,60)||"Sin_nombre");
    
    const saveRecording=async(blob)=>{
        const db=await openRecordingDb();
        const createdAt=new Date().toISOString();
        const clientName=getClientName();
        const cameraName=cameraSelect.selectedOptions?.[0]?.textContent?.trim()||"Camara";
        const timestamp=createdAt.replace(/[:.]/g,"-");
        const extension=blob.type.toLowerCase().includes("mp4")?"mp4":"webm";
        const fileName="UnityStream_"+safeRecordingName(clientName)+"_"+safeRecordingName(cameraName)+"_"+timestamp+"."+extension;
        const entry={
            id:crypto.randomUUID?crypto.randomUUID():String(Date.now()),
            createdAt,
            durationMs:Date.now()-recordingStartedAt,
            deviceId,
            clientName,
            cameraName,
            fileName,
            blob,
            size:blob.size,
            mimeType:blob.type
        };
        await new Promise((resolve,reject)=>{
            const tx=db.transaction("sessions","readwrite");
            tx.objectStore("sessions").put(entry);
            tx.oncomplete=resolve;
            tx.onerror=()=>reject(tx.error);
            tx.onabort=()=>reject(tx.error||new Error("No se pudo completar el guardado."));
        });
        db.close();
        return entry;
    };
    
    const getRecordings=async()=>{
        const db=await openRecordingDb();
        const items=await new Promise((resolve,reject)=>{
            const tx=db.transaction("sessions","readonly");
            const request=tx.objectStore("sessions").getAll();
            request.onsuccess=()=>resolve(request.result||[]);
            request.onerror=()=>reject(request.error);
        });
        db.close();
        return items.sort((a,b)=>b.createdAt.localeCompare(a.createdAt));
    };
    
    const deleteRecording=async id=>{
        const db=await openRecordingDb();
        await new Promise((resolve,reject)=>{
            const tx=db.transaction("sessions","readwrite");
            tx.objectStore("sessions").delete(id);
            tx.oncomplete=resolve;
            tx.onerror=()=>reject(tx.error);
            tx.onabort=()=>reject(tx.error||new Error("No se pudo eliminar la grabación."));
        });
        db.close();
    };
    
    const formatRecordingDuration=ms=>{
        const seconds=Math.max(0,Math.floor(ms/1000));
        return Math.floor(seconds/60)+":"+String(seconds%60).padStart(2,"0");
    };
    
    const renderRecordings=async()=>{
        try{
            const items=await getRecordings();
            recordingsList.replaceChildren();
            if(!items.length){
                const empty=document.createElement("p");
                empty.textContent="No hay grabaciones guardadas.";
                recordingsList.append(empty);
                return;
            }
            for(const item of items){
                const row=document.createElement("div");
                row.className="recording-item";
                const info=document.createElement("div");
                const title=document.createElement("strong");
                const meta=document.createElement("small");
                const actions=document.createElement("div");
                title.textContent=(item.clientName||"Cliente")+" · "+(item.cameraName||"Cámara");
                meta.textContent=new Date(item.createdAt).toLocaleString()+" · "+formatRecordingDuration(item.durationMs)+" · "+(item.size/1048576).toFixed(1)+" MB";
                info.append(title,meta);
                actions.className="recording-actions";
    
                const play=document.createElement("button");
                play.textContent="Reproducir";
                play.addEventListener("click",()=>{
                    if(recordingObjectUrl)URL.revokeObjectURL(recordingObjectUrl);
                    recordingObjectUrl=URL.createObjectURL(item.blob);
                    recordingPlayback.src=recordingObjectUrl;
                    recordingPlayback.dataset.recordingId=item.id;
                    recordingPlayback.load();
                    recordingStorageStatus.textContent="Cargando grabación…";
                    recordingPlayback.play().catch(error=>{
                recordingStorageStatus.textContent="No se pudo reproducir esta grabación: "+error.message;
            });
                });
    
                const download=document.createElement("button");
                download.textContent="Descargar";
                download.addEventListener("click",()=>{
                    const url=URL.createObjectURL(item.blob);
                    const link=document.createElement("a");
                    link.href=url;
                    link.download=item.fileName||("UnityStream_"+safeRecordingName(item.clientName||"Cliente")+"_"+safeRecordingName(item.cameraName||"Camara")+"_"+item.createdAt.replace(/[:.]/g,"-")+"."+(item.mimeType?.toLowerCase().includes("mp4")?"mp4":"webm"));
                    link.click();
                    setTimeout(()=>URL.revokeObjectURL(url),1000);
                });
    
                const remove=document.createElement("button");
                remove.textContent="Eliminar";
                remove.className="danger";
                remove.addEventListener("click",()=>{
                    pendingRecordingDeleteId=item.id;
                    deleteConfirmTitle.textContent="Eliminar grabación";
                    deleteConfirmDescription.textContent="¿Deseas eliminar la grabación de "+(item.clientName||"Cliente")+" · "+(item.cameraName||"Cámara")+"? Esta acción no se puede deshacer.";
                    deleteConfirmModal.hidden=false;
                    deleteConfirmCancel.focus();
                });
    
                actions.append(play,download,remove);
                row.append(info,actions);
                recordingsList.append(row);
            }
        }catch(error){
            recordingStorageStatus.textContent="No se pudo acceder al almacenamiento: "+error.message;
        }
    };
    
    // ── Ciclo de grabación sin alterar el vídeo en directo ────────────────
    const setRecordingUi=(active)=>{
        recordToggle.classList.toggle("record-toggle-active",active);
        recordToggle.title=active?"Detener grabación":"Iniciar grabación";
        recordToggle.setAttribute("aria-label",active?"Detener grabación":"Iniciar grabación");
    };
    
    const releaseRecordingCapture=()=>{
        if(recordingCaptureStream){
            recordingCaptureStream.getTracks().forEach(track=>{
                try{track.stop();}catch{}
            });
            recordingCaptureStream=null;
        }
    };
    
    const finishRecording=async()=>{
        const recorder=mediaRecorder;
        if(!recorder)return;
        const blob=new Blob(recordingChunks,{type:recorder.mimeType||"video/webm"});
        recordingChunks=[];
        releaseRecordingCapture();
        mediaRecorder=null;
        recordingState="idle";
        setRecordingUi(false);
    
        if(blob.size===0){
            report("La grabación terminó, pero no se recibieron datos de vídeo.","error");
            return;
        }
    
        try{
            await saveRecording(blob);
            recordingStorageStatus.textContent="Grabación guardada en este navegador.";
            if(!recordingPanel.hidden)await renderRecordings();
            // Detención silenciosa: guardar sin interrumpir la vista del directo.
        }catch(error){
            recordingStorageStatus.textContent="No se pudo guardar la grabación: "+error.message;
            report("No se pudo guardar la grabación: "+error.message,"error");
        }
    };
    
    const stopRecording=()=>{
        if(recordingState!=="recording"||!mediaRecorder)return;
        recordingState="stopping";
        try{
            if(mediaRecorder.state==="recording")mediaRecorder.stop();
        }catch(error){
            releaseRecordingCapture();
            mediaRecorder=null;
            recordingState="idle";
            setRecordingUi(false);
            report("No se pudo finalizar la grabación: "+error.message,"error");
        }
    };
    
    const startRecording=async()=>{
        if(recordingState!=="idle")return;
        if(!window.MediaRecorder){report("Este navegador no admite grabación de vídeo.","error");return;}
        if(!video.srcObject||video.readyState<HTMLMediaElement.HAVE_CURRENT_DATA||video.videoWidth===0){
            report("La transmisión principal todavía no tiene imagen para grabar.","error");return;
        }
        try{
            recordingState="starting";
            recordingChunks=[];
            // Clonar las pistas recibidas: MediaRecorder usa las copias y nunca pausa
            // ni sustituye las pistas que mantienen visible el directo.
            const sourceTracks=video.srcObject.getTracks().filter(track=>track.readyState==="live");
            recordingCaptureStream=new MediaStream(sourceTracks.map(track=>track.clone()));
            const tracks=recordingCaptureStream.getTracks().filter(track=>track.readyState==="live");
            if(!tracks.some(track=>track.kind==="video"))throw new Error("La cámara principal no entregó una pista de vídeo.");
            // MP4 real (H.264/AAC) únicamente cuando el navegador lo soporta.
            const mp4Types=["video/mp4;codecs=avc1.42E01E,mp4a.40.2","video/mp4;codecs=avc1","video/mp4"];
            const mimeType=mp4Types.find(type=>MediaRecorder.isTypeSupported(type));
            if(!mimeType)throw new Error("Este navegador no admite grabación MP4. Actualiza Chrome/Edge o utiliza un navegador compatible; no se guardará un archivo WebM con extensión MP4.");
            mediaRecorder=new MediaRecorder(recordingCaptureStream,{mimeType});
            recordingStartedAt=Date.now();
            recordingState="recording";
            mediaRecorder.ondataavailable=event=>{if(event.data&&event.data.size>0)recordingChunks.push(event.data);};
            mediaRecorder.onerror=event=>{report("Error de grabación: "+(event.error?.message||"desconocido"),"error");if(recordingState==="recording")stopRecording();};
            mediaRecorder.onstop=()=>{finishRecording();};
            mediaRecorder.start(1000);
            setRecordingUi(true);
            // Inicio silencioso: el directo principal permanece visible.
        }catch(error){
            releaseRecordingCapture();
            mediaRecorder=null;recordingState="idle";setRecordingUi(false);
            report("No se pudo iniciar la grabación: "+error.message,"error");
        }
    };
    
    recordToggle.addEventListener("click",()=>{
        if(recordingState==="recording")stopRecording();
        else if(recordingState==="idle")startRecording();
    });
    
    recordingsOpen.addEventListener("click",()=>{
        recordingPanel.hidden=false;
        renderRecordings();
    });
    recordingPlayback.addEventListener("error",()=>{
        const mediaError=recordingPlayback.error;
        const details=mediaError?" código "+mediaError.code:"";
        recordingStorageStatus.textContent="Error al abrir la grabación"+details+". Prueba descargar el archivo para comprobarlo.";
    });
    recordingPlayback.addEventListener("loadedmetadata",()=>{
        recordingStorageStatus.textContent="Reproducción lista · "+recordingPlayback.videoWidth+"×"+recordingPlayback.videoHeight;
    });
    recordingsClose.addEventListener("click",()=>{
        recordingPanel.hidden=true;
        recordingPlayback.pause();
    });
    
    window.addEventListener("beforeunload",()=>{
        if(mediaRecorder&&mediaRecorder.state!=="inactive"){
            try{mediaRecorder.stop();}catch{}
        }
        releaseRecordingCapture();
        if(recordingObjectUrl)URL.revokeObjectURL(recordingObjectUrl);
    });
    // ── Gestos, zoom y desplazamiento del panel de vista en planta ────────
    const topViewViewport=document.getElementById("topViewViewport"),topViewToolbar=document.getElementById("topViewToolbar"),topViewView={panMode:false,drag:null,panelDrag:null};
    const isTopViewWorkspace=()=>document.body.classList.contains("viewer-map-active")||document.body.classList.contains("viewer-editor-active");
    const sendTopViewZoom=factor=>{if(topViewVisible&&topViewPanel.classList.contains("expanded")&&sceneControl?.readyState==="open")sendEditor({type:"topView.zoom",value:factor});};
    document.getElementById("topViewZoomOut").addEventListener("click",()=>sendTopViewZoom(1.2));
    document.getElementById("topViewZoomIn").addEventListener("click",()=>sendTopViewZoom(1/1.2));
    document.getElementById("topViewPanButton").addEventListener("click",()=>{if(document.body.classList.contains("viewer-map-active")||!topViewVisible||!topViewPanel.classList.contains("expanded"))return;topViewView.panMode=!topViewView.panMode;topViewPanel.classList.toggle("pan-mode",topViewView.panMode||document.body.classList.contains("viewer-map-active"));document.getElementById("topViewPanButton").classList.toggle("active",topViewView.panMode);});
    document.getElementById("topViewFullscreen").addEventListener("click",()=>{if(!topViewVisible)return;if(document.body.classList.contains("viewer-map-active"))activateMapCompactWorkspace();else activateMapWorkspace();});
    topViewToolbar.addEventListener("pointerdown",e=>{if(e.target.closest("button")||topViewPanel.classList.contains("expanded"))return;const r=topViewPanel.getBoundingClientRect();topViewView.panelDrag={x:e.clientX,y:e.clientY,left:r.left,top:r.top};topViewToolbar.setPointerCapture(e.pointerId);});
    topViewToolbar.addEventListener("pointermove",e=>{if(!topViewView.panelDrag)return;const d=topViewView.panelDrag,left=Math.max(0,Math.min(innerWidth-topViewPanel.offsetWidth,d.left+e.clientX-d.x)),top=Math.max(0,Math.min(innerHeight-topViewPanel.offsetHeight,d.top+e.clientY-d.y));topViewPanel.style.left=left+"px";topViewPanel.style.top=top+"px";topViewPanel.style.right="auto";topViewPanel.style.bottom="auto";});
    const stopTopPanelDrag=()=>topViewView.panelDrag=null;topViewToolbar.addEventListener("pointerup",stopTopPanelDrag);topViewToolbar.addEventListener("pointercancel",stopTopPanelDrag);
    topViewViewport.addEventListener("wheel",e=>{if(!topViewVisible||!topViewPanel.classList.contains("expanded"))return;e.preventDefault();sendTopViewZoom(e.deltaY<0?1/1.12:1.12);},{passive:false});
    const topViewPointers=new Map();
    let topViewGesture=null, suppressTouchClickUntil=0;
    const getTopViewGesture=(a,b)=>{const dx=b.x-a.x,dy=b.y-a.y;return{distance:Math.max(1,Math.hypot(dx,dy)),midX:(a.x+b.x)/2,midY:(a.y+b.y)/2};};
    topViewViewport.addEventListener("pointerdown",e=>{
        // Los botones flotantes de acciones no deben iniciar un gesto sobre la escena.
        if(e.target.closest("button, .object-actions, .viewer-scene-touch-controls"))return;
        if(!topViewVisible||!topViewPanel.classList.contains("expanded")||sceneControl?.readyState!=="open")return;
        const mapOnly=document.body.classList.contains("viewer-map-active");
        if(e.pointerType==="touch"||(!mapOnly&&topViewView.panMode)){
            if(topViewView.panMode)e.preventDefault();
            topViewPointers.set(e.pointerId,{x:e.clientX,y:e.clientY,startX:e.clientX,startY:e.clientY,pointerType:e.pointerType});
            try{topViewViewport.setPointerCapture(e.pointerId);}catch{}
            if(topViewPointers.size===2){
                e.preventDefault();
                const points=[...topViewPointers.values()],g=getTopViewGesture(points[0],points[1]);
                topViewGesture={distance:g.distance,midX:g.midX,midY:g.midY};
                topViewView.drag=null;
            }else if(topViewPointers.size===1&&!mapOnly&&topViewView.panMode){
                const r=topViewViewport.getBoundingClientRect();
                topViewView.drag={x:e.clientX,y:e.clientY,width:r.width,height:r.height};
            }
        }
    });
    topViewViewport.addEventListener("pointermove",e=>{
        if(!topViewPointers.has(e.pointerId))return;
        const tracked=topViewPointers.get(e.pointerId);topViewPointers.set(e.pointerId,{...tracked,x:e.clientX,y:e.clientY});
        if(topViewPointers.size>=2){
            e.preventDefault();
            const points=[...topViewPointers.values()],g=getTopViewGesture(points[0],points[1]),previous=topViewGesture;
            if(previous){
                const rect=topViewViewport.getBoundingClientRect();
                const zoomFactor=Math.max(.85,Math.min(1.18,previous.distance/g.distance));
                if(Math.abs(zoomFactor-1)>.003)sendTopViewZoom(zoomFactor);
                if(!document.body.classList.contains("viewer-map-active")){
                    const dx=(g.midX-previous.midX)/rect.width,dy=(g.midY-previous.midY)/rect.height;
                    if(Math.abs(dx)+Math.abs(dy)>.001)sendEditor({type:"topView.pan",x:dx,y:dy});
                }
            }
            topViewGesture={distance:g.distance,midX:g.midX,midY:g.midY};
            return;
        }
        if(!document.body.classList.contains("viewer-map-active")&&topViewView.panMode&&topViewView.drag){
            const d=topViewView.drag,rect=topViewViewport.getBoundingClientRect(),dx=(e.clientX-d.x)/rect.width,dy=(e.clientY-d.y)/rect.height;
            d.x=e.clientX;d.y=e.clientY;
            if(Math.abs(dx)+Math.abs(dy)>.0001)sendEditor({type:"topView.pan",x:dx,y:dy});
        }
    });
    const stopTopGesture=e=>{
        const tracked=topViewPointers.get(e.pointerId);
        if(e.target.closest("button, .object-actions, .viewer-scene-touch-controls")){topViewPointers.delete(e.pointerId);if(topViewPointers.size<2)topViewGesture=null;return;}
        if(tracked&&tracked.pointerType==="touch"&&!document.body.classList.contains("viewer-map-active")&&topViewPointers.size===1&&!topViewView.panMode&&Math.hypot(e.clientX-tracked.startX,e.clientY-tracked.startY)<12){
            suppressTouchClickUntil=Date.now()+700;
            handleEditorSurfaceClick(e,topViewVideo,true);
        }
        topViewPointers.delete(e.pointerId);
        if(topViewPointers.size<2)topViewGesture=null;
        if(topViewPointers.size===0)topViewView.drag=null;
        else if(topViewPointers.size===1&&topViewView.panMode){
            const remaining=[...topViewPointers.values()][0],rect=topViewViewport.getBoundingClientRect();
            topViewView.drag={x:remaining.x,y:remaining.y,width:rect.width,height:rect.height};
        }
    };
    topViewViewport.addEventListener("pointerup",stopTopGesture);
    topViewViewport.addEventListener("pointercancel",stopTopGesture);
    topViewViewport.addEventListener("lostpointercapture",stopTopGesture);
    // ── Estado del reproductor, reproducción y utilidades WebRTC ─────────
    const report = (text, state = "waiting") => {
        message.textContent = text; message.classList.toggle("hidden", state === "connected" || state === "success"); try { if (window.parent !== window) window.parent.postMessage({ type: "unitystream:viewer-status", state, message: text }, location.origin); } catch { }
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
    const send = data => { if (socket?.readyState !== WebSocket.OPEN) return false; try { socket.send(JSON.stringify(data)); return true; } catch (error) { console.warn("[UnityStream][SIGNALING] No se pudo enviar el mensaje:", error); return false; } };
    // API compartida: los comandos usan el MISMO WebSocket viewer que ya mantiene el streaming.
    window.UnityStreamViewerChannel = {
        send,
        isOpen: () => socket?.readyState === WebSocket.OPEN,
        getPublisherId: () => publisherId
    };
    const resetMetrics = () => { lastStats = null; for (const id of ["fps", "bitrate", "resolution", "loss", "rtt"]) document.getElementById(id).textContent = "—"; };
    const stopStats = () => { if (statsTimer !== null) { clearInterval(statsTimer); statsTimer = null; } resetMetrics(); };
    const closePeer = () => {
        stopStats();
        selectionHighlight.hidden=true; transformGizmo.hidden=true; selectedObjectScreen=null;
        topViewAvailable=false; topViewVisible=false; document.body.classList.remove("viewer-map-active","viewer-editor-active"); const navTopView=document.getElementById("navTopView"); navTopView.disabled=true; navTopView.classList.remove("active"); navTopView.setAttribute("aria-pressed","false"); topViewPanel.classList.remove("visible","expanded","pan-mode");
        if (peer) { peer.onicecandidate = null; peer.ontrack = null; peer.onconnectionstatechange = null; peer.oniceconnectionstatechange = null; peer.ondatachannel = null; peer.close(); peer = null; }
        sceneControl = null; setEditorEnabled(false);
        pendingIce = []; video.srcObject = null; pendingAuxiliaryTracks.clear();topViewTrackMid=-1;previewTrackMid=-1; video.classList.remove("camera-unavailable");mainVideoPausedForTopView=false;mainVideoPauseSignalSent=false; topViewVideo.srcObject = null; previewVideo.srcObject = null;previewAvailable=false;previewVisible=false;previewPanel.classList.remove("visible");topViewPanel.classList.remove("visible","expanded");topViewVisible=false; receivedVideoTracks = 0; lastNetworkLost = null; lastNetworkReceived = null; lastNetworkReport = 0;
    };
    // ── Pistas WebRTC auxiliares (vista en planta y vista previa) ────────
    const attachAuxiliaryTrack=(mid,stream)=>{
        const track=stream?.getVideoTracks?.()[0];if(!track)return false;
        if(Number(mid)===topViewTrackMid&&topViewTrackMid>=0){
            topViewVideo.srcObject=stream;topViewAvailable=true;document.getElementById("navTopView").disabled=false;document.getElementById("navEditor").disabled=!viewerCanEdit||!editorReady;
            track.addEventListener("ended",()=>{topViewAvailable=false;topViewVisible=false;document.body.classList.remove("viewer-map-active","viewer-editor-active","viewer-map-compact");setMainVideoReceiving(true);const navTopView=document.getElementById("navTopView");navTopView.disabled=true;navTopView.classList.remove("active");navTopView.setAttribute("aria-pressed","false");topViewPanel.classList.remove("visible","expanded","pan-mode");setEditorPanelVisible(false);});
            // La vista Mapa existente se presenta automáticamente en formato compacto.
            // No se crea ni se alimenta una segunda vista de mapa.
            activateMapCompactWorkspace();return true;
        }
        if(Number(mid)===previewTrackMid&&previewTrackMid>=0){
            if(!viewerCanEdit){track.stop();return true;}
            previewVideo.srcObject=stream;previewAvailable=true;previewStatus.textContent="Pista de cámara recibida; activando…";
            const markPreviewLive=()=>{previewStatus.textContent="CÁMARA CERCANA EN VIVO";previewStatus.classList.add("live");if(previewVisible&&streamActive)previewVideo.play().catch(()=>{});};
            if(!track.muted)markPreviewLive();track.addEventListener("unmute",markPreviewLive);track.addEventListener("mute",()=>{previewStatus.textContent="Señal de cámara temporalmente pausada";previewStatus.classList.remove("live");});
            track.addEventListener("ended",()=>{previewAvailable=false;previewVisible=false;previewPanel.classList.remove("visible");previewVideo.srcObject=null;previewStatus.textContent="La cámara cercana se desconectó.";previewStatus.classList.remove("live");});
            setPreviewReceiving(!!selectedObjectScreen&&topViewVisible&&topViewPanel.classList.contains("expanded")&&editorPanel.classList.contains("visible"),true);return true;
        }
        return false;
    };
    const classifyPendingAuxiliaryTracks=()=>{for(const [mid,stream] of [...pendingAuxiliaryTracks])if(attachAuxiliaryTrack(mid,stream))pendingAuxiliaryTracks.delete(mid);};
    const flushIce = async () => { if (!peer?.remoteDescription) return; for (const candidate of pendingIce.splice(0)) await peer.addIceCandidate(candidate); };
    // ── Estado del editor remoto y utilidades del canal de datos ─────────
    const editorPanel = document.getElementById("sceneEditor"), prefabList = document.getElementById("prefabList"), editorStatus = document.getElementById("editorStatus"), selectionHighlight = document.getElementById("selectionHighlight");
    const createdObjectsList = document.getElementById("createdObjectsList"), createdObjectsCount = document.getElementById("createdObjectsCount");
    let selectedPrefabId = ""; let selectedObjectScreen = null; const transformGizmo = document.getElementById("transformGizmo");
    const editorButtons = ["editorPlace","editorSelect"].map(id => document.getElementById(id));
    const editorToggle = document.getElementById("editorToggle");
    const setEditorEnabled = enabled => { editorReady = !!enabled; clearTimeout(editorCheckTimer); editorCheckTimer = null; editorButtons.forEach(b => b.disabled = !editorReady); prefabList.querySelectorAll(".prefab-item").forEach(b => b.disabled = !editorReady); transformGizmo.hidden = !editorReady || !selectedObjectScreen; editorToggle.disabled = true; editorToggle.hidden = true; const navEditor=document.getElementById("navEditor"); navEditor.disabled=!editorReady; if (!editorReady) { editorPanel.classList.remove("visible"); navEditor.classList.remove("active"); navEditor.setAttribute("aria-pressed","false"); hideEditorOverlays(); } };
    createdObjectsList.replaceChildren(); createdObjectsCount.textContent = "0 objetos";
    const applyRoleVisibility = isAdministrator => {
        const setDisplay = (element, visible) => { if (element) element.style.setProperty("display", visible ? "" : "none", "important"); };
        const adminOnlyIds=["qualitySelect","cameraSelect","recordToggle","recordingsOpen","commandsToggle","editorToggle","commandStatus","commandPause","commandResume","commandReconnect","statsButton"];
        adminOnlyIds.forEach(id=>{const element=document.getElementById(id);if(element){setDisplay(element,isAdministrator);if(!isAdministrator)element.disabled=true;else if(!["qualitySelect","cameraSelect","editorToggle"].includes(id))element.disabled=false;}});
        ["qualitySelect","cameraSelect"].forEach(id=>{const element=document.getElementById(id);if(element)setDisplay(element.parentElement,isAdministrator);});
        setDisplay(document.getElementById("stats"),isAdministrator);
        setDisplay(document.getElementById("navTopView"),true);
        setDisplay(document.getElementById("navEditor"),isAdministrator);
        setDisplay(document.getElementById("mobileControlsToggle"),isAdministrator);
        setDisplay(document.getElementById("topViewPanel"),true);
        const commands=document.getElementById("commandsPanel"),recordings=document.getElementById("recordingPanel");if(commands){setDisplay(commands,isAdministrator);if(!isAdministrator)commands.hidden=true;}if(recordings){setDisplay(recordings,isAdministrator);if(!isAdministrator)recordings.hidden=true;}
        const actionBar=document.getElementById("mobileActions");
        if(actionBar){[...actionBar.children].forEach(element=>{const keep=["fitButton","fullscreenButton"].includes(element.id);setDisplay(element,isAdministrator||keep);if(!isAdministrator&&!keep)element.disabled=true;});}
    };
    const setViewerPermissions = canEdit => { viewerCanEdit=!!canEdit; applyRoleVisibility(viewerCanEdit); const navEditor=document.getElementById("navEditor"),navTopView=document.getElementById("navTopView"); navEditor.hidden=!viewerCanEdit;navEditor.disabled=!viewerCanEdit||!editorReady;navTopView.hidden=false;if(!viewerCanEdit){editorPanel.classList.remove("visible");document.body.classList.remove("viewer-editor-active");navEditor.classList.remove("active");navEditor.setAttribute("aria-pressed","false");setEditorEnabled(false);previewAvailable=false;previewVisible=false;previewPanel.classList.remove("visible");previewVideo.srcObject=null;}};
    applyRoleVisibility(false);
    const setEditorStatus = (text, state = "") => { if (!editorStatus) return; editorStatus.textContent = text; editorStatus.className = "scene-editor-status" + (state ? " " + state : ""); };
    const renderCreatedObjects = items => {
        createdObjectsList.replaceChildren();
        createdObjectsCount.textContent = items.length + (items.length === 1 ? " objeto" : " objetos");
        if (!items.length) {
            const empty = document.createElement("div");
            empty.className = "created-objects-empty";
            empty.textContent = "Todavía no has creado objetos.";
            createdObjectsList.appendChild(empty);
            return;
        }
        items.forEach(item => {
            const row = document.createElement("div");
            row.className = "created-object-row";
            row.dataset.objectId = item.id;
            const name = document.createElement("span");
            name.className = "created-object-name";
            name.textContent = item.name || item.prefabId || "Objeto";
            const eye = document.createElement("button");
            eye.type = "button";
            eye.className = "created-object-eye";
            eye.title = "Centrar vista en este objeto";
            eye.setAttribute("aria-label", "Centrar vista en " + name.textContent);
            eye.innerHTML = "&#128065;";
            eye.addEventListener("click", () => focusCreatedObject(item.id));
            row.addEventListener("dblclick", () => focusCreatedObject(item.id));
            row.append(name, eye);
            createdObjectsList.appendChild(row);
        });
    };
    const focusCreatedObject = objectId => {
        if (!topViewVisible || !topViewPanel.classList.contains("expanded")) {
            setEditorStatus("Abre la vista de planta ampliada para centrar un objeto.", "error");
            return;
        }
        sendEditor({type:"topView.focus", objectId});
    };
    const sendEditor = data => { if ((!editorReady && data.type !== "editor.list") || !sceneControl || sceneControl.readyState !== "open") { setEditorStatus("La conexión del editor se perdió. Espera a que Unity vuelva a estar disponible.", "error"); setEditorEnabled(false); return false; } sceneControl.send(JSON.stringify(data)); setEditorStatus("Enviando operación a Unity…"); return true; };
    let editorMode = "place";
    const modeHint = document.getElementById("editorModeHint");
    const editorDeviceHelp = document.getElementById("editorDeviceHelp");
    const editorIsTouch = navigator.maxTouchPoints > 0 || window.matchMedia("(pointer: coarse)").matches;
    const editorDeviceKind = (() => { const ua=navigator.userAgent||"", platform=navigator.platform||"", ipad=/iPad/i.test(ua)||(platform==="MacIntel"&&navigator.maxTouchPoints>1), android=/Android/i.test(ua), mobile=/Mobi|iPhone|iPod|Windows Phone/i.test(ua); return ipad||(android&&!mobile)?"tablet":(mobile||(android&&/Mobile/i.test(ua)))?"mobile":"pc"; })();
    // La tablet puede presentarse como PC cuando el navegador usa "Sitio de escritorio".
    const editorTabletLayout = editorDeviceKind === "tablet" ||
        (window.matchMedia("(min-width:761px) and (max-width:1366px)").matches && editorIsTouch);
    document.body.classList.toggle("viewer-tablet-device", editorTabletLayout);
    if (editorDeviceHelp) editorDeviceHelp.textContent = editorDeviceKind === "pc"
        ? "PC: elige un prefab y haz clic en la escena para colocarlo. Haz clic en un objeto para seleccionarlo. Mover: flechas X/Z y RePág/AvPág Y. Rotar: Q/E (Y), R/F (X), T/G (Z)."
        : editorDeviceKind === "tablet"
        ? "TABLET: selecciona un prefab y toca la escena para colocarlo. Toca un objeto para seleccionarlo y usa sus acciones Mover, Rotar o Eliminar. En la vista superior, activa Desplazar y arrastra con un dedo."
        : "MÓVIL: selecciona un prefab y toca la escena para colocarlo. Toca un objeto para seleccionarlo y usa los botones de acciones. En la vista superior, activa Desplazar y arrastra con el dedo. Gira el teléfono a horizontal para trabajar con más espacio.";
    
    const cancelPrefabSelection = () => {
        const hadSelectedObject = !!selectedObjectScreen;
        selectedPrefabId = "";
        prefabList.querySelectorAll(".prefab-item").forEach(button => {
            button.classList.remove("active");
            button.setAttribute("aria-selected", "false");
        });
        selectedObjectScreen = null;
        updateTouchControlsVisibility();
        transformGizmo.hidden = true;
        selectionHighlight.hidden = true;
        setPreviewReceiving(false);
        if (hadSelectedObject && sceneControl?.readyState === "open") sendEditor({ type: "object.deselect" });
        if (editorReady && editorPanel.classList.contains("visible")) setEditorMode("select");
        setEditorStatus("Selección cancelada. El editor y la vista en planta siguen abiertos.", "success");
    };
    document.getElementById("cancelSelectionButton").addEventListener("click", event => {
        event.preventDefault();
        event.stopPropagation();
        cancelPrefabSelection();
    });
    
    const updateTouchControlsVisibility = () => {
        const touchControls = document.getElementById("sceneTouchControls");
        const touchMoveGroup = document.getElementById("touchMoveGroup");
        const touchRotateGroup = document.getElementById("touchRotateGroup");
        const hasSelectedObject = !!selectedObjectScreen && selectedObjectScreen.visible !== false;
        if (editorTabletLayout) {
            touchMoveGroup.hidden = !hasSelectedObject;
            touchRotateGroup.hidden = !hasSelectedObject;
            touchControls.hidden = !hasSelectedObject;
            if (hasSelectedObject) touchControls.open = true;
            return;
        }
        const showMoveControls = editorMode === "move";
        const showRotateControls = editorMode === "rotate";
        touchMoveGroup.hidden = !showMoveControls;
        touchRotateGroup.hidden = !showRotateControls;
        touchControls.hidden = !showMoveControls && !showRotateControls;
    };
    const deselectCurrentObject = () => {
        const hadSelectedObject = !!selectedObjectScreen;
        selectedObjectScreen = null;
        updateTouchControlsVisibility();
        transformGizmo.hidden = true;
        selectionHighlight.hidden = true;
        setPreviewReceiving(false);
        if (hadSelectedObject && sceneControl?.readyState === "open") {
            sendEditor({ type: "object.deselect" });
        }
        if (editorReady) setEditorMode("select");
    };
    const setEditorMode = mode => {
        editorMode = mode;
        updateTouchControlsVisibility(); editorButtons.forEach(b => b.classList.toggle("active", b.id === "editor" + mode[0].toUpperCase() + mode.slice(1))); document.getElementById("player").className = "player editor-" + mode + "-mode"; document.getElementById("editorModeTitle").textContent = "Modo " + (mode === "place" ? "colocar" : mode === "select" ? "seleccionar" : mode === "rotate" ? "rotar" : "mover"); modeHint.textContent = mode === "place" ? (editorIsTouch ? "Selecciona un prefab y toca una superficie en la imagen." : "Selecciona un prefab y haz clic en una superficie.") : mode === "select" ? (editorIsTouch ? "Toca un objeto creado por el editor para seleccionarlo." : "Haz clic en un objeto creado por el editor para seleccionarlo.") : mode === "rotate" ? (editorIsTouch ? "Usa las acciones del objeto para cambiar la rotación." : "Usa Q/E, R/F o T/G para rotar el objeto.") : (editorIsTouch ? "Usa las acciones del objeto o la vista superior para ajustarlo." : "Usa las flechas y RePág/AvPág para mover el objeto."); setEditorStatus(mode === "place" ? "Elige un prefab y haz clic en el terreno." : mode === "select" ? "Haz clic sobre un objeto editable para seleccionarlo." : mode === "rotate" ? "Rotación por teclado: Q/E (Y), R/F (X), T/G (Z)." : "Movimiento por teclado: flechas X/Z y RePág/AvPág Y."); if(selectedObjectScreen) placeGizmo(selectedObjectScreen.x,selectedObjectScreen.y); };
    editorButtons[0].addEventListener("click", () => { setEditorMode("place"); }); editorButtons[1].addEventListener("click", () => { setEditorMode("select"); });
    document.getElementById("objectMoveAction").addEventListener("click",()=>setEditorMode("move"));
    document.getElementById("objectRotateAction").addEventListener("click",()=>setEditorMode("rotate"));
    // ── Diálogo de confirmación y controles táctiles de transformación ──
    const deleteConfirmModal=document.getElementById("deleteConfirmModal");
    const deleteConfirmCancel=document.getElementById("deleteConfirmCancel");
    const deleteConfirmAccept=document.getElementById("deleteConfirmAccept");
    const deleteConfirmTitle=document.getElementById("deleteConfirmTitle");
    const deleteConfirmDescription=document.getElementById("deleteConfirmDescription");
    let pendingRecordingDeleteId=null;
    const closeDeleteConfirm=()=>{deleteConfirmModal.hidden=true;if(pendingRecordingDeleteId!==null){document.getElementById("recordingsOpen").focus();}else{document.getElementById("objectDeleteAction").focus();}};
    document.getElementById("objectDeleteAction").addEventListener("click",()=>{pendingRecordingDeleteId=null;deleteConfirmTitle.textContent="Eliminar objeto";deleteConfirmDescription.textContent="¿Estás seguro de que deseas eliminar esta instancia de la escena? Esta acción no se puede deshacer.";deleteConfirmModal.hidden=false;deleteConfirmCancel.focus();});
    deleteConfirmCancel.addEventListener("click",closeDeleteConfirm);
    deleteConfirmAccept.addEventListener("click",async()=>{const recordingId=pendingRecordingDeleteId;closeDeleteConfirm();if(recordingId!==null){try{await deleteRecording(recordingId);await renderRecordings();if(recordingPlayback.src&&recordingPlayback.dataset.recordingId===recordingId){recordingPlayback.pause();recordingPlayback.removeAttribute("src");recordingPlayback.load();}}catch(error){recordingStorageStatus.textContent="No se pudo eliminar la grabación: "+error.message;}}else{sendEditor({type:"object.delete"});}});
    deleteConfirmModal.addEventListener("click",event=>{if(event.target===deleteConfirmModal)closeDeleteConfirm();});
    document.addEventListener("keydown",event=>{if(deleteConfirmModal.hidden)return;if(event.key==="Escape"){event.preventDefault();event.stopPropagation();closeDeleteConfirm();}else if(event.key==="Enter"&&document.activeElement===deleteConfirmAccept){event.preventDefault();deleteConfirmAccept.click();}});
    prefabList.addEventListener("click", event => { const item = event.target.closest(".prefab-item"); if (!item || item.disabled) return; selectedPrefabId = item.dataset.prefabId; prefabList.querySelectorAll(".prefab-item").forEach(b => { const active = b === item; b.classList.toggle("active", active); b.setAttribute("aria-selected", String(active)); }); if(!topViewVisible)activateEditorWorkspace(); if(!topViewPanel.classList.contains("expanded")){topViewPanel.classList.add("expanded");topViewPanel.classList.add("visible");topViewVisible=true;setTopViewReceiving(true);} setMainVideoReceiving(false);setEditorPanelVisible(true);setEditorMode("place");setPreviewReceiving(!!selectedObjectScreen); });
    const touchControlTimers=new Map();
    const runTouchTransform=button=>{const action=button.dataset.touchAction,axis=button.dataset.axis,value=Number(button.dataset.value);if(!viewerCanEdit||!editorReady||!selectedObjectScreen||!editorPanel.classList.contains("visible")){setEditorStatus("Selecciona primero un objeto en la escena.","error");return;}if(action==="move"){if(editorMode!=="move")setEditorMode("move");sendEditor({type:"object.translate",axis,value});}else{if(editorMode!=="rotate")setEditorMode("rotate");sendEditor({type:"object.rotate",axis,degrees:value,keyboardStep:true});}};
    document.querySelectorAll("[data-touch-action]").forEach(button=>{
        const stop=()=>{const timer=touchControlTimers.get(button);if(timer){clearInterval(timer);touchControlTimers.delete(button);}button.classList.remove("pressed");};
        button.addEventListener("pointerdown",event=>{if(event.pointerType==="mouse"&&event.button!==0)return;event.preventDefault();button.setPointerCapture(event.pointerId);stop();runTouchTransform(button);touchControlTimers.set(button,setInterval(()=>runTouchTransform(button),150));button.classList.add("pressed");});
        ["pointerup","pointercancel","lostpointercapture"].forEach(name=>button.addEventListener(name,stop));
        button.addEventListener("contextmenu",event=>event.preventDefault());
    });
    // ── Conversión de coordenadas de vídeo y resaltado de selección ──────
    let sceneZoom=1; const applySceneZoom=()=>{video.style.transform=`scale(${sceneZoom})`;}; const getVideoContentRect = (target=video) => { const host=target===topViewVideo?topViewViewport:target,r=host.getBoundingClientRect(); if(!target.videoWidth||!target.videoHeight)return null; const targetFit=target===video?fitMode:"contain"; const scale=(targetFit==="cover"?Math.max:Math.min)(r.width/target.videoWidth,r.height/target.videoHeight),baseW=target.videoWidth*scale,baseH=target.videoHeight*scale,z=target===video?sceneZoom:1,w=baseW*z,h=baseH*z; return {left:r.left+(r.width-w)/2,top:r.top+(r.height-h)/2,width:w,height:h}; };
    let gizmoViewTarget=video;
    const setGizmoView = topView => { gizmoViewTarget=topView?topViewVideo:video; const host=topView?topViewViewport:player; if(transformGizmo.parentElement!==host)host.appendChild(transformGizmo); if(selectionHighlight.parentElement!==host)host.appendChild(selectionHighlight); };
    const positionOverlay = (element,x,y,w=0,h=0,target=gizmoViewTarget) => { const content=getVideoContentRect(target); if(!content){element.hidden=true;return;} const host=(target===topViewVideo?topViewViewport:player).getBoundingClientRect(); element.style.left=(content.left-host.left+x*content.width)+"px"; element.style.top=(content.top-host.top+(1-y)*content.height)+"px"; if(w)element.style.width=(w*content.width)+"px"; if(h)element.style.height=(h*content.height)+"px"; };
    const placeGizmo = (x, y, d = null) => { if(d&&typeof d.topView==="boolean")setGizmoView(d.topView); const visible=Number.isFinite(x)&&Number.isFinite(y)&&x>=0&&x<=1&&y>=0&&y<=1; selectedObjectScreen = {x,y,visible}; updateTouchControlsVisibility(); if (!visible || !editorReady || !editorPanel.classList.contains("visible") || editorMode === "place" || editorMode === "select") { transformGizmo.hidden = true; return; } if(gizmoViewTarget===topViewVideo){transformGizmo.style.left="auto";transformGizmo.style.right="12px";transformGizmo.style.top="12px";transformGizmo.style.bottom="auto";transformGizmo.style.transform="none";}else{positionOverlay(transformGizmo,x,y,0,0,gizmoViewTarget);} transformGizmo.hidden=false; document.getElementById("objectMoveAction").classList.toggle("active",editorMode==="move"); document.getElementById("objectRotateAction").classList.toggle("active",editorMode==="rotate"); };
    const placeSelectionHighlight = d => { if(typeof d.topView==="boolean")setGizmoView(d.topView); if(!topViewVisible||!topViewPanel.classList.contains("expanded")||!editorPanel.classList.contains("visible")||!(d.screenWidth>0&&d.screenHeight>0&&d.screenLeft>=0&&d.screenTop>=0&&d.screenLeft+d.screenWidth<=1.001&&d.screenTop+d.screenHeight<=1.001)){selectionHighlight.hidden=true;return;} positionOverlay(selectionHighlight,d.screenLeft+d.screenWidth/2,1-(d.screenTop+d.screenHeight/2),d.screenWidth,d.screenHeight,gizmoViewTarget); selectionHighlight.hidden=false; };
    const editorLibrary = document.querySelector(".editor-library"), prefabToggle = document.getElementById("prefabToggle"), prefabCount = document.getElementById("prefabCount");
    prefabToggle.addEventListener("click", () => { const collapsed = editorLibrary.classList.toggle("collapsed"); prefabToggle.setAttribute("aria-expanded", String(!collapsed)); });
    const hideEditorOverlays = () => { transformGizmo.hidden = true; selectionHighlight.hidden = true; };
    const setEditorPanelVisible = open => {
        const visible = !!open && viewerCanEdit && editorReady && topViewVisible && topViewPanel.classList.contains("expanded") && document.body.classList.contains("viewer-editor-active");
        editorPanel.classList.toggle("visible", visible);
        if (editorReady) {
            sendEditor({ type: "editor.view", topView: visible });
            sendEditor({ type: "topView.follow", enabled: topViewVisible && !topViewPanel.classList.contains("expanded") });
        }
        if (visible) {
            setEditorMode(editorMode);
            setPreviewReceiving(!!selectedObjectScreen);
        } else {
            deselectCurrentObject();
            hideEditorOverlays();
            setPreviewReceiving(false);
        }
    };
    // ── Controles independientes de recepción y pausa por pista de vídeo ─
    let mainVideoPausedForTopView = false;
    let mainVideoPauseSignalSent = false;
    const setMainVideoReceiving = active => {
        if (!active) {
            mainVideoPausedForTopView = true;
            video.pause();
            video.classList.add("camera-unavailable");
            if (publisherId && !mainVideoPauseSignalSent) {
                send({ type: "main_video_pause", targetId: publisherId });
                mainVideoPauseSignalSent = true;
            }
            return;
        }
        if (mainVideoPausedForTopView) {
            if (publisherId && mainVideoPauseSignalSent)
                send({ type: "main_video_resume", targetId: publisherId });
            mainVideoPauseSignalSent = false;
            mainVideoPausedForTopView = false;
            video.classList.remove("camera-unavailable");
            if (streamActive) tryPlayVideo();
        }
    };
    const setTopViewReceiving = active => {
        if (!topViewAvailable || !topViewVideo.srcObject) return;
        send({ type: active ? "top_view_resume" : "top_view_pause", targetId: publisherId });
        if (active) { if (streamActive) topViewVideo.play().catch(() => { }); }
        else topViewVideo.pause();
    };
    const setPreviewReceiving = (active, forceSignal = false) => {
        // La tarjeta de perspectiva debe mostrarse al seleccionar/colocar un objeto,
        // aunque la tercera pista WebRTC todavía no haya llegado.
        const shouldShow=!!active&&viewerCanEdit&&topViewVisible&&topViewPanel.classList.contains("expanded")&&!!selectedObjectScreen;
        const changed=shouldShow!==previewVisible;
        previewVisible=shouldShow;previewPanel.classList.toggle("visible",shouldShow);
        previewStatus.textContent = shouldShow
            ? (previewAvailable ? "Conectando cámara cercana…" : "Esperando pista de cámara cercana de Unity…")
            : "";
        previewStatus.classList.toggle("live", false);
        if((!changed&&!forceSignal)||!publisherId||!previewAvailable)return;
        send({type:shouldShow?"preview_resume":"preview_pause",targetId:publisherId});
        if(shouldShow&&streamActive)previewVideo.play().catch(()=>{});
        else previewVideo.pause();
    };
    const closeEditorWorkspace = () => {
        const leavingEditor = document.body.classList.contains("viewer-editor-active");
        if (leavingEditor) sendEditor({type:"topView.zoom.restore"});
        setEditorPanelVisible(false);
        editorPanel.classList.remove("collapsed","visible");
        document.querySelector(".editor-library")?.classList.remove("collapsed");
        selectedPrefabId="";
        prefabList.querySelectorAll(".prefab-item").forEach(item=>{item.classList.remove("active");item.setAttribute("aria-selected","false");});
        const touchControls=document.getElementById("sceneTouchControls");
        if(touchControls)touchControls.open=false;
        document.getElementById("touchMoveGroup").hidden=true;
        document.getElementById("touchRotateGroup").hidden=true;
        previewPanel.classList.remove("visible");
        setPreviewReceiving(false);
        hideEditorOverlays();
        selectedObjectScreen=null;
        updateTouchControlsVisibility();
        const closeButton=document.getElementById("editorClose");
        closeButton.textContent="−";
        closeButton.setAttribute("aria-expanded","true");
        closeButton.setAttribute("aria-label","Contraer editor");
        const navEditor=document.getElementById("navEditor");
        navEditor.classList.remove("active");
        navEditor.setAttribute("aria-pressed","false");
    };
    const activateMapCompactWorkspace = () => {
        if(!topViewAvailable||!topViewVideo.srcObject)return;
        closeEditorWorkspace();
        sendEditor({type:"topView.workspace",enabled:true});
        topViewVisible=true;
        topViewPanel.classList.add("visible");
        topViewPanel.classList.remove("expanded","pan-mode");
        topViewView.panMode=false;
        document.getElementById("topViewPanButton").classList.remove("active");
        document.body.classList.remove("viewer-map-active","viewer-editor-active");
        document.body.classList.add("viewer-map-compact");
        const navTopView=document.getElementById("navTopView");
        navTopView.classList.add("active");navTopView.setAttribute("aria-pressed","true");
        document.getElementById("topViewFullscreen").title="Ampliar mapa";document.getElementById("topViewFullscreen").setAttribute("aria-label","Ampliar mapa");
        document.getElementById("navTransmission").classList.add("active");
        document.getElementById("navTransmission").setAttribute("aria-current","page");
        navTopView.removeAttribute("aria-current");
        setMainVideoReceiving(true);
        setTopViewReceiving(true);
        sendEditor({type:"topView.follow",enabled:true});
        const navEditor=document.getElementById("navEditor");
        navEditor.classList.remove("active");navEditor.setAttribute("aria-pressed","false");
    };
    const activateMapWorkspace = () => {
        if(!topViewAvailable||!topViewVideo.srcObject)return;
        closeEditorWorkspace();
        sendEditor({type:"topView.workspace",enabled:true});
        topViewVisible=true;
        topViewPanel.classList.add("visible","expanded");
        topViewPanel.classList.remove("pan-mode");
        topViewView.panMode=false;
        document.getElementById("topViewPanButton").classList.remove("active");
        document.body.classList.add("viewer-map-active");
        document.body.classList.remove("viewer-editor-active","viewer-map-compact");
        const navTopView=document.getElementById("navTopView");
        navTopView.classList.add("active");navTopView.setAttribute("aria-pressed","true");
        document.getElementById("topViewFullscreen").title="Reducir mapa";document.getElementById("topViewFullscreen").setAttribute("aria-label","Reducir mapa");
        document.getElementById("navTransmission").classList.remove("active");document.getElementById("navTransmission").removeAttribute("aria-current");
        setMainVideoReceiving(false);
        setTopViewReceiving(true);
        sendEditor({type:"topView.follow",enabled:true});
        const navEditor=document.getElementById("navEditor");
        navEditor.classList.remove("active");navEditor.setAttribute("aria-pressed","false");
    };
    const activateEditorWorkspace = () => {
        if(!viewerCanEdit||!editorReady||!topViewAvailable||!topViewVideo.srcObject)return;
        if(!document.body.classList.contains("viewer-editor-active")) {
            editorReturnMapMode = document.body.classList.contains("viewer-map-active") || (topViewVisible && topViewPanel.classList.contains("expanded") && !document.body.classList.contains("viewer-map-compact")) ? "expanded" : "compact";
            sendEditor({type:"topView.zoom.save"});
        }
        sendEditor({type:"topView.workspace",enabled:true});
        topViewVisible=true;
        topViewPanel.classList.add("visible","expanded");
        topViewPanel.classList.remove("pan-mode");
        topViewView.panMode=false;
        document.body.classList.add("viewer-editor-active");
        document.body.classList.remove("viewer-map-active","viewer-map-compact");
        document.getElementById("topViewPanButton").classList.remove("active");
        const navTopView=document.getElementById("navTopView");
        navTopView.classList.remove("active");navTopView.setAttribute("aria-pressed","false");
        const navEditor=document.getElementById("navEditor");
        navEditor.classList.add("active");navEditor.setAttribute("aria-pressed","true");
        setMainVideoReceiving(false);
        setTopViewReceiving(true);
        setEditorPanelVisible(true);
        setEditorMode("place");
        setPreviewReceiving(!!selectedObjectScreen);
        sendEditor({type:"topView.follow",enabled:false});
    };
    // Navegación lateral: contraer/expandir y sincronizar accesibilidad.
    // El colapso del menú se gestiona una sola vez desde viewer/index.html.
    document.getElementById("navTransmission").addEventListener("click",()=>{if(topViewAvailable&&topViewVideo.srcObject)activateMapCompactWorkspace();else{closeEditorWorkspace();document.body.classList.remove("viewer-map-active","viewer-editor-active","viewer-map-compact");setMainVideoReceiving(true);}});
    document.getElementById("navTopView").addEventListener("click",()=>{if(document.body.classList.contains("viewer-editor-active")){if(editorReturnMapMode==="expanded")activateMapWorkspace();else activateMapCompactWorkspace();}else if(document.body.classList.contains("viewer-map-compact"))activateMapWorkspace();else activateMapCompactWorkspace();});
    document.getElementById("navEditor").addEventListener("click",()=>{document.body.classList.remove("mobile-controls-open");mobileControlsToggle.setAttribute("aria-expanded","false");mobileControlsToggle.querySelector("span").textContent="Controles";activateEditorWorkspace();});
    document.getElementById("editorToggle").addEventListener("click", () => setEditorPanelVisible(!editorPanel.classList.contains("visible")));
    const editorCollapseButton = document.getElementById("editorClose");
    editorCollapseButton.textContent = "−";
    editorCollapseButton.setAttribute("aria-label", "Contraer editor");
    editorCollapseButton.setAttribute("aria-expanded", "true");
    editorCollapseButton.addEventListener("click", () => {
        const collapsed = editorPanel.classList.toggle("collapsed");
        if (collapsed) deselectCurrentObject();
        editorCollapseButton.textContent = collapsed ? "+" : "−";
        editorCollapseButton.setAttribute("aria-label", collapsed ? "Expandir editor" : "Contraer editor");
        editorCollapseButton.setAttribute("aria-expanded", String(!collapsed));
    });
    // ── Entrada de ratón y teclado para editar la escena remotamente ─────
    const videoPoint = (event,target=video) => { const content=getVideoContentRect(target); if(!content)return null; const x=(event.clientX-content.left)/content.width,y=1-(event.clientY-content.top)/content.height; return x<0||x>1||y<0||y>1?null:{x,y}; };
    const handleEditorSurfaceClick = (event,target,topView) => { if(!topView||!topViewVisible||!topViewPanel.classList.contains("expanded")||topViewView.panMode||!sceneControl||sceneControl.readyState!=="open"||!editorPanel.classList.contains("visible"))return; setGizmoView(true); const p=videoPoint(event,target); if(!p){setEditorStatus("Pulsa dentro de la imagen.","error");return;} if(editorMode==="place"){if(!selectedPrefabId){setEditorStatus("Selecciona un prefab de la biblioteca antes de colocarlo.", "error");return;}sendEditor({type:"object.place",prefabId:selectedPrefabId,x:p.x,y:p.y,topView});}else if(editorMode==="select")sendEditor({type:"object.select",x:p.x,y:p.y,topView});else if(topView&&editorMode==="move")sendEditor({type:"object.move",x:p.x,y:p.y,topView:true}); };
    video.addEventListener("click", event => { /* La transmisión principal es sólo visualización. */ });
    // El viewport recibe el click aunque Pointer Capture retargetee el gesto táctil al contenedor.
    topViewViewport.addEventListener("click", event => {
        if(event.target.closest("button")||Date.now()<suppressTouchClickUntil)return;
        handleEditorSurfaceClick(event,topViewVideo,true);
    });
    // Las transformaciones se realizan mediante teclado; ya no hay gizmos de flechas ni anillos.
    
    
    window.addEventListener("keydown",e=>{
        if(e.target instanceof HTMLElement&&(e.target.isContentEditable||["INPUT","TEXTAREA","SELECT"].includes(e.target.tagName)))return;
        if(e.key==="F7"){e.preventDefault();if(viewerCanEdit&&editorReady)setEditorPanelVisible(!editorPanel.classList.contains("visible"));return;}
        if(e.key==="F8"){e.preventDefault();if(document.body.classList.contains("viewer-map-active"))document.getElementById("navTransmission").click();else if(document.body.classList.contains("viewer-editor-active")){if(editorReturnMapMode==="expanded")activateMapWorkspace();else activateMapCompactWorkspace();}else activateMapWorkspace();return;}
        if (e.key === "Escape") {
            if (selectedPrefabId || selectedObjectScreen || previewVisible) {
                e.preventDefault();
                cancelPrefabSelection();
            }
            return;
        }
        if(!viewerCanEdit||!editorReady||!editorPanel.classList.contains("visible")||!selectedObjectScreen||!sceneControl||sceneControl.readyState!=="open")return;
        const moveKeys={ArrowLeft:["x",-1],ArrowRight:["x",1],ArrowUp:["z",1],ArrowDown:["z",-1],PageUp:["y",1],PageDown:["y",-1]};
        const rotateKeys={q:["y",-1],e:["y",1],r:["x",-1],f:["x",1],t:["z",-1],g:["z",1]};
        const key=e.key.length===1?e.key.toLowerCase():e.key;
        if(editorMode==="move"&&moveKeys[key]){e.preventDefault();sendEditor({type:"object.translate",axis:moveKeys[key][0],value:moveKeys[key][1]});}
        else if(editorMode==="rotate"&&rotateKeys[key]){e.preventDefault();sendEditor({type:"object.rotate",axis:rotateKeys[key][0],degrees:rotateKeys[key][1],keyboardStep:true});}
    });
    // ── Creación de conexiones WebRTC y recepción de pistas multimedia ──
    const createPeer = () => {
        closePeer(); peer = new RTCPeerConnection({ iceServers: [] });
        peer.ondatachannel = event => {
            if(event.channel.label!=="unitystream-scene-control"){event.channel.close();return;}
            sceneControl=event.channel;
            sceneControl.onopen=()=>{setEditorEnabled(false);setEditorStatus("Verificando el componente de edición en Unity…");sendEditor({type:"editor.list"});editorCheckTimer=setTimeout(()=>{if(!editorReady){setEditorStatus("El editor no respondió. Comprueba que UnityStreamRemoteSceneEditor esté activo en la escena y vuelve a conectar.", "error");}},4500);};
            sceneControl.onclose=()=>{setEditorEnabled(false);setEditorStatus("Se perdió el canal de edición. Esperando reconexión.", "error");};
            sceneControl.onerror=()=>{setEditorEnabled(false);setEditorStatus("Error en el canal de edición.", "error");};
            sceneControl.onmessage=e=>{let d;try{d=JSON.parse(e.data)}catch{return;}
                if(d.type==="editor.prefabs"){setEditorEnabled(true);if(topViewVisible&&topViewPanel.classList.contains("expanded"))setEditorPanelVisible(true);prefabList.replaceChildren();selectedPrefabId="";prefabCount.textContent=(d.items?.length||0)+" prefabs disponibles";if(d.items?.length){(d.items||[]).forEach((item,index)=>{const button=document.createElement("button");button.type="button";button.className="prefab-item";button.dataset.prefabId=item.id;button.disabled=!editorReady;button.setAttribute("role","option");button.setAttribute("aria-selected","false");button.innerHTML='<span class="prefab-icon" aria-hidden="true">⬡</span><span class="prefab-copy"><span class="prefab-name"></span><span class="prefab-id"></span></span>';if(typeof item.image==="string"&&item.image.startsWith("data:image/png;base64,")){const thumb=document.createElement("img");thumb.className="prefab-thumbnail";thumb.alt="";thumb.src=item.image;button.querySelector(".prefab-icon").replaceChildren(thumb);}button.querySelector(".prefab-name").textContent=item.name||"Prefab";button.querySelector(".prefab-id").textContent=item.id;prefabList.appendChild(button);});}else{const empty=document.createElement("div");empty.className="prefab-empty";empty.textContent="No hay prefabs permitidos. Añádelos en UnityStreamRemoteSceneEditor.";prefabList.appendChild(empty);}setEditorStatus(d.items?.length?"Editor listo. Selecciona una superficie para colocar el prefab.":"Editor activo, pero no hay prefabs permitidos.",d.items?.length?"success":"");}
                else if(d.type==="editor.objects"){renderCreatedObjects(d.items||[]);}
                else if(d.type==="map.symbols.catalog"){
                    (d.items||[]).forEach(item=>{if(!item?.id||!item.data)return;const icon=new Image();icon.onload=()=>renderTopViewSymbols(currentTopViewSymbols);icon.src=item.data;topViewSymbolImages.set(item.id,icon);});
                    renderTopViewSymbols(currentTopViewSymbols);
                }
                else if(d.type==="map.symbols"){renderTopViewSymbols(d.items||[]);}
                else if(d.type==="object.overlay"&&d.success&&d.objectId){placeSelectionHighlight(d);placeGizmo(d.screenX,d.screenY,d);setPreviewReceiving(true);}
                else if(d.type?.startsWith("object.")){if(d.type==="object.deselected"&&d.success){selectedObjectScreen=null;updateTouchControlsVisibility();transformGizmo.hidden=true;selectionHighlight.hidden=true;updateTouchControlsVisibility();setPreviewReceiving(false);setEditorMode("select");}else if(d.type==="object.deleted"&&d.success){selectedObjectScreen=null;transformGizmo.hidden=true;selectionHighlight.hidden=true;updateTouchControlsVisibility();setPreviewReceiving(false);setEditorMode("select");}else if(d.success&&d.objectId){placeSelectionHighlight(d);if(d.type==="object.selected"||d.type==="object.placed")setEditorMode("move");placeGizmo(d.screenX,d.screenY,d);setPreviewReceiving(true);}else if(d.type==="object.selected"&&!d.success){selectedObjectScreen=null;transformGizmo.hidden=true;selectionHighlight.hidden=true;updateTouchControlsVisibility();setPreviewReceiving(false);setEditorMode("select");}setEditorStatus(d.message||(d.success?"Operación completada.":"No se pudo completar."),d.success?"success":"error");}
            };
        };
        peer.ontrack = event => {
            const incomingStream = new MediaStream([event.track]);
            const fallbackTrackIndex = receivedVideoTracks++;
            const negotiatedMid = event.transceiver?.mid;
            const trackIndex = negotiatedMid !== null && negotiatedMid !== undefined && /^\d+$/.test(String(negotiatedMid))
                ? Number(negotiatedMid)
                : fallbackTrackIndex;
            console.info("[UnityStream][WEBRTC] Pista recibida", {
                id: event.track.id,
                kind: event.track.kind,
                mid: negotiatedMid,
                fallbackIndex: fallbackTrackIndex,
                assignedIndex: trackIndex,
                muted: event.track.muted,
                readyState: event.track.readyState,
                transceiverDirection: event.transceiver?.currentDirection
            });
            if(trackIndex===0){
                video.srcObject=incomingStream;
            }else{
                if(!attachAuxiliaryTrack(trackIndex,incomingStream))pendingAuxiliaryTracks.set(trackIndex,incomingStream);
            }
            if(trackIndex!==0)return;
    
            if (!streamActive) { stopStats(); video.pause(); topViewVideo.pause(); setPreviewReceiving(false);send({type:"top_view_pause",targetId:publisherId}); report("Transmisión pausada por este espectador.", "paused"); return; }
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
    // ── Identidad del espectador y estadísticas de conexión ─────────────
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
                let inbound = null, fallbackInbound = null, pair = null;
                reportSet.forEach(stat => {
                    if (stat.type === "inbound-rtp" && stat.kind === "video" && !stat.isRemote) { if (!fallbackInbound) fallbackInbound = stat; if (String(stat.mid) === "0") inbound = stat; }
                    if (stat.type === "candidate-pair" && stat.state === "succeeded" && stat.nominated) pair = stat;
                });
                inbound = inbound || fallbackInbound;
                if (!inbound) return;
                const now = performance.now(), bytes = inbound.bytesReceived || 0;
                let rateKbps = 0;
                if (lastStats && now > lastStats.time) rateKbps = Math.max(0, (bytes - lastStats.bytes) * 8 / ((now - lastStats.time) / 1000) / 1000);
                lastStats = { time: now, bytes };
                document.getElementById("fps").textContent = (inbound.framesPerSecond ?? 0).toFixed(0);
                document.getElementById("bitrate").textContent = rateKbps >= 1000 ? (rateKbps / 1000).toFixed(1) + " Mbps" : Math.round(rateKbps) + " Kbps";
                document.getElementById("resolution").textContent = (inbound.frameWidth || video.videoWidth || 0) + " × " + (inbound.frameHeight || video.videoHeight || 0);
                const lost = inbound.packetsLost || 0, received = inbound.packetsReceived || 0, total = lost + received;
                document.getElementById("loss").textContent = total ? ((lost / total) * 100).toFixed(2) + "%" : "0%";
                const rttMs = pair?.currentRoundTripTime != null ? pair.currentRoundTripTime * 1000 : 0;
                const lossPercent = total ? (lost / total) * 100 : 0;
                document.getElementById("rtt").textContent = rttMs ? Math.round(rttMs) + " ms" : "—";
                if (publisherId && now - lastNetworkReport >= 2000) {
                    if (lastNetworkLost !== null && lastNetworkReceived !== null) {
                        const intervalLost = Math.max(0, lost - lastNetworkLost);
                        const intervalReceived = Math.max(0, received - lastNetworkReceived);
                        const intervalTotal = intervalLost + intervalReceived;
                        const intervalLoss = intervalTotal ? (intervalLost / intervalTotal) * 100 : 0;
                        send({
                            type: "network_quality", targetId: publisherId, rttMs, lossPercent: intervalLoss,
                            bitrateKbps: rateKbps, fps: inbound.framesPerSecond ?? 0,
                            frameWidth: inbound.frameWidth || video.videoWidth || 0,
                            frameHeight: inbound.frameHeight || video.videoHeight || 0,
                            jitterMs: (inbound.jitter || 0) * 1000,
                            packetsLost: lost, packetsReceived: received,
                            framesDropped: inbound.framesDropped || 0,
                            connectionState: currentPeer.connectionState,
                            iceConnectionState: currentPeer.iceConnectionState,
                            cameraId: cameraSelect.value || "", quality: qualitySelect.value || ""
                        });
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
    const sendRemoteCommand = commandName => {
        if (!publisherId) { report("No hay un emisor conectado para recibir comandos.", "waiting"); return; }
        const commandId = (window.crypto && crypto.randomUUID) ? crypto.randomUUID() : ("cmd-" + Date.now() + "-" + Math.random().toString(16).slice(2));
        send({ type: "command", targetId: publisherId, commandId, commandName });
        report("Comando " + commandName + " enviado. Esperando respuesta…", "waiting");
    };
    document.getElementById("commandStatus").addEventListener("click", () => sendRemoteCommand("get_status"));
    document.getElementById("commandPause").addEventListener("click", () => sendRemoteCommand("pause_stream"));
    document.getElementById("commandResume").addEventListener("click", () => sendRemoteCommand("resume_stream"));
    document.getElementById("commandReconnect").addEventListener("click", () => sendRemoteCommand("reconnect"));
    document.getElementById("statsButton").addEventListener("click", () => statsPanel.classList.toggle("visible"));
    // ── Controles adaptables y navegación en dispositivos móviles ───────
    const mobileControlsToggle=document.getElementById("mobileControlsToggle");
    const applyDashboardDisplayMode = () => {
        const embeddedInDashboard = window.parent !== window;
        const multiGrid = embeddedInDashboard && parentClientCount > 1 && !parentFocused;
        document.body.classList.toggle("viewer-multi-grid", multiGrid);
        const fullscreenTitle = embeddedInDashboard
            ? (parentFocused ? "Volver a la cuadrícula" : "Ampliar esta transmisión")
            : (document.fullscreenElement ? "Salir de pantalla completa" : "Pantalla completa");
        fullscreenButton.title = fullscreenTitle;
        fullscreenButton.setAttribute("aria-label", fullscreenTitle);
        if (multiGrid) {
            document.body.classList.remove("mobile-controls-open");
            mobileControlsToggle.setAttribute("aria-expanded", "false");
            mobileControlsToggle.querySelector("span").textContent = "Controles";
            setEditorPanelVisible(false);
            if (topViewVisible) {
                topViewVisible = false;
                topViewPanel.classList.remove("visible", "expanded", "pan-mode");
                setTopViewReceiving(false);
                setMainVideoReceiving(true);
            }
        }
    };
    mobileControlsToggle.addEventListener("click",()=>{const opened=document.body.classList.toggle("mobile-controls-open");mobileControlsToggle.setAttribute("aria-expanded",String(opened));mobileControlsToggle.querySelector("span").textContent=opened?"Cerrar":"Controles";});
    document.getElementById("navTransmission").addEventListener("click",()=>{document.body.classList.remove("mobile-controls-open");mobileControlsToggle.setAttribute("aria-expanded","false");mobileControlsToggle.querySelector("span").textContent="Controles";});
    document.getElementById("navEditor").addEventListener("click",()=>{document.body.classList.remove("mobile-controls-open");mobileControlsToggle.setAttribute("aria-expanded","false");mobileControlsToggle.querySelector("span").textContent="Controles";});
    document.getElementById("navTopView").addEventListener("click",()=>{document.body.classList.remove("mobile-controls-open");mobileControlsToggle.setAttribute("aria-expanded","false");mobileControlsToggle.querySelector("span").textContent="Controles";});
    document.getElementById("fitButton").addEventListener("click", () => {
        fitMode = fitMode === "contain" ? "cover" : "contain"; video.style.objectFit = fitMode;
        document.getElementById("fitButton").title = fitMode === "contain" ? "Ajustar imagen" : "Rellenar imagen"; document.getElementById("fitButton").setAttribute("aria-label", fitMode === "contain" ? "Ajustar imagen" : "Rellenar imagen");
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
            else { report("Reanudando recepción de vídeo…", "waiting"); if (video.srcObject) { tryPlayVideo(); startStats(); } if(topViewVisible)setTopViewReceiving(true);if(selectedObjectScreen&&topViewVisible&&editorPanel.classList.contains("visible"))setPreviewReceiving(true); }
            return;
        }
        if (event.data?.type === "unitystream:client-count") {
            parentClientCount = Number(event.data.count);
            applyDashboardDisplayMode();
            fullscreenButton.disabled = false;
            applyDashboardDisplayMode();
        }
    });
    window.addEventListener("message", event => {
        if (window.parent === window || event.origin !== location.origin || event.source !== window.parent) return;
        if (event.data?.type === "unitystream:focus-state") { parentFocused = event.data.focused === true; applyDashboardDisplayMode(); }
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
    document.addEventListener("fullscreenchange", () => { if (window.parent === window) applyDashboardDisplayMode(); });
    if (!deviceId) { report("Error: falta el identificador del dispositivo.", "error"); return; }
    // ── Señalización WebSocket, reconexión y distribución de mensajes ────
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
            window.dispatchEvent(new CustomEvent("unitystream:signaling-message", { detail: data }));
            try {
                if (data.type === "hello") { setViewerPermissions(data.canEdit===true); report(data.canEdit?"Acceso de edición asignado. Esperando al emisor Unity…":"Modo espectador: solo visualización de cámara."); } 
                else if (data.type === "viewer_access") { setViewerPermissions(data.canEdit===true); report(data.message || (data.canEdit?"Acceso al editor concedido.":"Modo solo visualización."), "connected"); }
                else if (data.type === "publisher_connected") {
                    publisherId = data.publisherId;
                    if (mainVideoPausedForTopView && !mainVideoPauseSignalSent) {
                        send({ type: "main_video_pause", targetId: publisherId });
                        mainVideoPauseSignalSent = true;
                    }
    
                    const clientName = getClientName();
    
                    report(`Emisor conectado: ${clientName}. Negociando vídeo…`);
                }
                else if (data.type === "waiting_for_publisher") report("El emisor aún no está conectado.");
                else if (data.type === "offer") {
                    publisherId = data.from;
                    if (mainVideoPausedForTopView && !mainVideoPauseSignalSent) {
                        send({ type: "main_video_pause", targetId: publisherId });
                        mainVideoPauseSignalSent = true;
                    }
                    createPeer(); await peer.setRemoteDescription({ type: "offer", sdp: data.sdp }); await flushIce();
                    const answer = await peer.createAnswer(); await peer.setLocalDescription(answer);
                    send({ type: "answer", targetId: publisherId, sdp: peer.localDescription.sdp }); if (!streamActive) send({ type: "pause_stream", targetId: publisherId }); report(streamActive ? "Oferta recibida. Configurando reproducción…" : "Vídeo pausado para este espectador.", "waiting");
                } else if (data.type === "ice") {
                    const candidate = { candidate: data.candidate, sdpMid: data.sdpMid, sdpMLineIndex: data.sdpMLineIndex };
                    if (peer?.remoteDescription) await peer.addIceCandidate(candidate); else pendingIce.push(candidate);
                } else if (data.type === "camera_catalog") {
                    const cameras = Array.isArray(data.cameras) ? data.cameras : [];
                    topViewTrackMid=Number.isInteger(Number(data.topViewMid))?Number(data.topViewMid):-1;previewTrackMid=Number.isInteger(Number(data.previewMid))?Number(data.previewMid):-1;classifyPendingAuxiliaryTracks();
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
                } else if (data.type === "camera_selected") {
                    if (data.cameraId) cameraSelect.value = data.cameraId;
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
                } else if (data.type === "quality_updated") {
                    if (data.quality) qualitySelect.value = data.quality;
                    report("Calidad de transmisión aplicada: " + (data.quality || qualitySelect.value) + ".", "connected");
                } else if (data.type === "command_result") {
                    const label = data.commandName || "comando";
                    if (data.status === "executed") {
                        let detail = data.result || "Comando ejecutado.";
                        try { if (typeof detail === "string" && detail.startsWith("{")) detail = JSON.stringify(JSON.parse(detail), null, 2); } catch { }
                        report("Comando " + label + " completado: " + detail, "connected");
                    } else {
                        report("Error en " + label + ": " + (data.error || "No se pudo ejecutar el comando."), "error");
                    }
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
