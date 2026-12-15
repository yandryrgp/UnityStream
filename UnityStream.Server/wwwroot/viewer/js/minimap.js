/* MiniMapa 2D independiente de las pistas de vídeo y del Editor remoto. */
(() => {
    "use strict";

    const panel = document.getElementById("miniMapPanel");
    const canvas = document.getElementById("miniMapCanvas");
    if (!panel || !canvas) return;
    const ctx = canvas.getContext("2d");
    const state = {
        channel: null, initialized: false, config: null, markers: [],
        images: new Map(), terrainImages: new Map(), terrains: [], animation: 0, width: 220, height: 180, userZoom: 1
    };

    const resize = () => {
        const rect = panel.getBoundingClientRect();
        const width = Math.max(1, Math.floor(rect.width - 2));
        const height = Math.max(1, Math.floor(rect.height - 34));
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        state.width = width; state.height = height;
        canvas.width = Math.floor(width * dpr);
        canvas.height = Math.floor(height * dpr);
        canvas.style.width = width + "px";
        canvas.style.height = height + "px";
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        draw();
    };

    const loadSprites = sprites => {
        (sprites || []).forEach(item => {
            if (!item || !item.id || typeof item.dataUrl !== "string" || !item.dataUrl.startsWith("data:image/")) return;
            const image = new Image();
            image.onload = () => { state.images.set(item.id, image); draw(); };
            image.onerror = () => console.warn("[MiniMapa] No se pudo cargar el sprite:", item.id);
            image.src = item.dataUrl;
        });
    };

    const loadTerrains = terrains => {
        state.terrains = Array.isArray(terrains) ? terrains : [];
        state.terrains.forEach(item => {
            if (!item || !item.id || typeof item.dataUrl !== "string" || !item.dataUrl.startsWith("data:image/")) return;
            const image = new Image();
            image.onload = () => { state.terrainImages.set(item.id, image); draw(); };
            image.onerror = () => console.warn("[MiniMapa] No se pudo cargar el terreno:", item.id);
            image.src = item.dataUrl;
        });
    };

    const applyMessage = data => {
        if (!data || data.version !== 1) return;
        if (data.type === "minimap.init") {
            state.config = data;
            panel.style.setProperty("--minimap-width", Math.max(260, Math.min(600, Number(data.width) || 220)) + "px");
            panel.style.setProperty("--minimap-height", Math.max(280, Math.min(500, Number(data.height) || 180) + 110) + "px");
            state.markers = Array.isArray(data.markers) ? data.markers : [];
            state.initialized = true;
            loadSprites(data.sprites);
            loadTerrains(data.terrains);
            panel.hidden = false;
            resize();
        } else if (data.type === "minimap.update" && state.initialized) {
            if (Array.isArray(data.sprites)) loadSprites(data.sprites);
            state.markers = Array.isArray(data.markers) ? data.markers : [];
            state.config.centerX = data.centerX;
            state.config.centerZ = data.centerZ;
            state.config.referenceRotation = data.referenceRotation;
            draw();
        }
    };

    const attach = channel => {
        if (!channel || channel.label !== "unitystream-minimap") return false;
        detach();
        state.channel = channel;
        channel.onmessage = event => {
            try { applyMessage(JSON.parse(event.data)); }
            catch (error) { console.warn("[MiniMapa] Mensaje no válido:", error); }
        };
        channel.onclose = () => {
            state.channel = null;
            state.initialized = false;
            state.config = null;
            state.markers = [];
            state.terrainImages.clear();
            state.terrains = [];
            panel.hidden = true;
            draw();
        };
        channel.onerror = () => console.warn("[MiniMapa] Error en el canal de datos.");
        return true;
    };

    const detach = () => {
        if (state.channel) {
            state.channel.onmessage = null;
            state.channel.onclose = null;
            state.channel.onerror = null;
        }
        state.channel = null;
        state.initialized = false;
        state.config = null;
        state.markers = [];
        state.images.clear();
        state.terrainImages.clear();
        state.terrains = [];
        panel.hidden = true;
        draw();
    };

    const draw = () => {
        if (!ctx) return;
        const w = state.width, h = state.height;
        ctx.clearRect(0, 0, w, h);
        ctx.fillStyle = "#071321";
        ctx.fillRect(0, 0, w, h);
        if (!state.initialized || !state.config) {
            ctx.fillStyle = "#8fa6bc";
            ctx.font = "11px Segoe UI, sans-serif";
            ctx.textAlign = "center";
            ctx.fillText("Esperando datos de Unity…", w / 2, h / 2);
            return;
        }

        const c = state.config;
        const minX = Number(c.minX), maxX = Number(c.maxX);
        const minZ = Number(c.minZ), maxZ = Number(c.maxZ);
        if (![minX, maxX, minZ, maxZ].every(Number.isFinite) || maxX <= minX || maxZ <= minZ) return;
        const centerX = Number(c.centerX) || 0, centerZ = Number(c.centerZ) || 0;
        const zoom = Math.max(.1, Math.min(20, Number(c.zoom) || 1)) * state.userZoom;
        const spanX = (maxX - minX) / zoom, spanZ = (maxZ - minZ) / zoom;
        const left = centerX - spanX / 2, bottom = centerZ - spanZ / 2;
        const scale = Math.min((w - 18) / spanX, (h - 18) / spanZ);
        const mapW = spanX * scale, mapH = spanZ * scale;
        const ox = (w - mapW) / 2, oy = (h - mapH) / 2;

        ctx.save();
        ctx.beginPath(); ctx.rect(ox, oy, mapW, mapH); ctx.clip();
        ctx.fillStyle = "#0b1b2b"; ctx.fillRect(ox, oy, mapW, mapH);
        const terrainAngle = c.orientation === "follow" ? (Number(c.referenceRotation) || 0) * Math.PI / 180 : 0;
        const terrainCos = Math.cos(terrainAngle), terrainSin = Math.sin(terrainAngle);
        const terrainCenterPx = ox + mapW / 2, terrainCenterPy = oy + mapH / 2;
        state.terrains.forEach(terrain => {
            const image = state.terrainImages.get(terrain.id);
            if (!image || !image.complete || !image.naturalWidth) return;
            const terrainWidth = Number(terrain.maxX) - Number(terrain.minX);
            const terrainDepth = Number(terrain.maxZ) - Number(terrain.minZ);
            if (!(terrainWidth > 0 && terrainDepth > 0)) return;
            const sx = scale * terrainWidth / image.naturalWidth;
            const sz = scale * terrainDepth / image.naturalHeight;
            const a = sx * terrainCos, b = -sx * terrainSin;
            const cc = sz * terrainSin, d = sz * terrainCos;
            const tx = terrainCenterPx + (Number(terrain.minX) - centerX) * scale * terrainCos - (Number(terrain.maxZ) - centerZ) * scale * terrainSin;
            const ty = terrainCenterPy - ((Number(terrain.minX) - centerX) * scale * terrainSin + (Number(terrain.maxZ) - centerZ) * scale * terrainCos);
            ctx.save(); ctx.globalAlpha = 0.96; ctx.transform(a, b, cc, d, tx, ty);
            ctx.drawImage(image, 0, 0, image.naturalWidth, image.naturalHeight); ctx.restore();
        });
        ctx.strokeStyle = "#203a52"; ctx.lineWidth = 1;
        const step = Math.max(1, Math.pow(10, Math.floor(Math.log10(Math.max(spanX, spanZ) / 5))));
        for (let x = Math.ceil(left / step) * step; x <= left + spanX; x += step) {
            const px = ox + (x - left) * scale;
            ctx.beginPath(); ctx.moveTo(px, oy); ctx.lineTo(px, oy + mapH); ctx.stroke();
        }
        for (let z = Math.ceil(bottom / step) * step; z <= bottom + spanZ; z += step) {
            const py = oy + mapH - (z - bottom) * scale;
            ctx.beginPath(); ctx.moveTo(ox, py); ctx.lineTo(ox + mapW, py); ctx.stroke();
        }

        const referenceRotation = (Number(c.referenceRotation) || 0) * Math.PI / 180;
        const angle = c.orientation === "follow" ? referenceRotation : 0;
        const cos = Math.cos(angle), sin = Math.sin(angle);
        const centerPx = ox + mapW / 2, centerPy = oy + mapH / 2;
        (state.markers || []).forEach(marker => {
            const dx = (Number(marker.x) - centerX) * scale;
            const dz = (Number(marker.z) - centerZ) * scale;
            let px = centerPx + dx * cos - dz * sin;
            let py = centerPy - (dx * sin + dz * cos);
            if (px < ox - 12 || px > ox + mapW + 12 || py < oy - 12 || py > oy + mapH + 12) return;
            const size = marker.category === "player" ? 13 : 10;
            const sprite = state.images.get(marker.spriteId);
            ctx.save();
            ctx.translate(px, py);
            if (marker.category === "player" || c.orientation === "follow")
                ctx.rotate(((Number(marker.rotation) || 0) - (c.orientation === "follow" ? referenceRotation * 180 / Math.PI : 0)) * Math.PI / 180);
            if (sprite && sprite.complete && sprite.naturalWidth) {
                ctx.drawImage(sprite, -size / 2, -size / 2, size, size);
            } else {
                const glyphs = { player: "▲", waypoint: "●", object: "◆", target: "◎", poi: "★", destination: "⚑", vehicle: "▰", building: "⌂", enemy: "▲", ally: "◆", camera: "◉", spawn: "+" };
                ctx.font = "bold " + (size + 2) + "px Segoe UI Symbol, sans-serif";
                ctx.textAlign = "center"; ctx.textBaseline = "middle";
                ctx.fillStyle = marker.category === "player" ? "#69c5ff" :
                    marker.category === "target" ? "#ff7777" :
                    marker.category === "poi" ? "#ffd166" : "#d9e8f7";
                ctx.fillText(glyphs[marker.category] || "•", 0, 0);
            }
            ctx.restore();
        });
        ctx.restore();
        ctx.strokeStyle = "#36536d"; ctx.lineWidth = 1;
        ctx.strokeRect(ox + .5, oy + .5, mapW - 1, mapH - 1);
        ctx.fillStyle = "#8ca7c0"; ctx.font = "9px Segoe UI, sans-serif";
        ctx.textAlign = "left"; ctx.fillText(c.orientation === "follow" ? "SEGUIMIENTO" : "NORTE FIJO", 7, 12);
    };

    const changeZoom = factor => {
        state.userZoom = Math.max(0.5, Math.min(8, state.userZoom * factor));
        draw();
    };
    const zoomIn = document.getElementById("miniMapZoomIn");
    const zoomOut = document.getElementById("miniMapZoomOut");
    const zoomReset = document.getElementById("miniMapZoomReset");
    if (zoomIn) zoomIn.addEventListener("click", () => changeZoom(1.25));
    if (zoomOut) zoomOut.addEventListener("click", () => changeZoom(0.8));
    if (zoomReset) zoomReset.addEventListener("click", () => { state.userZoom = 1; draw(); });
    panel.addEventListener("wheel", event => {
        if (!state.initialized) return;
        event.preventDefault();
        changeZoom(event.deltaY < 0 ? 1.15 : 1 / 1.15);
    }, { passive: false });
    window.addEventListener("resize", resize);
    window.UnityStreamMiniMap = { attach, detach, redraw: draw };
    panel.hidden = true;
    resize();
})();
