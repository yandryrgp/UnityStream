(() => {
    const params = new URLSearchParams(location.search);
    const deviceId = params.get("deviceId");
    const api = async (url, options = {}) => {
        const response = await fetch(url, {
            credentials: "same-origin",
            cache: "no-store",
            ...options,
            headers: { "Accept": "application/json", "Content-Type": "application/json", ...(options.headers || {}) }
        });
        const raw = response.status === 204 ? "" : await response.text();
        let body = null;
        if (raw) {
            try { body = JSON.parse(raw); }
            catch { body = { error: raw.slice(0, 500) }; }
        }
        if (!response.ok) {
            const fallback = response.status === 400
                ? "El servidor rechazó los datos enviados. Revisa los campos e inténtalo de nuevo."
                : response.status === 401
                    ? "Usuario o contraseña incorrectos."
                    : response.status === 403
                        ? "No tienes acceso a esta sesión."
                        : `Error del servidor (HTTP ${response.status}).`;
            const error = new Error(body?.error || body?.message || fallback);
            error.status = response.status;
            throw error;
        }
        return body;
    };
    const gate = document.createElement("section");
    gate.id = "unityStreamAccessGate";
    gate.className = "us-access-gate";
    gate.hidden = true;
    gate.innerHTML = '<div class="us-access-card"><div class="us-access-brand">STREAMING <b>UNITY</b></div><div id="usAccessContent"></div></div>';
    // Este script se carga con defer al final del body. Inserta el bloqueo
    // inmediatamente para evitar la carrera entre fetch() y DOMContentLoaded.
    if (document.body) document.body.appendChild(gate);
    else document.addEventListener("DOMContentLoaded", () => document.body.appendChild(gate), { once: true });
    const content = () => gate.querySelector("#usAccessContent");
    const show = (title, description, fields, submitText, handler, secondary = "") => new Promise(resolve => {
        gate.hidden = false;
        if (!content()) {
            const error = new Error("No se pudo inicializar la pantalla de acceso. Recarga el visor.");
            gate.appendChild(document.createElement("div")).id = "usAccessContent";
            throw error;
        }
        content().innerHTML = `<h1>${title}</h1><p class="us-access-description">${description}</p><form id="usAccessForm">${fields}<div class="us-access-error" id="usAccessError" role="alert"></div><button class="us-access-submit" type="submit">${submitText}</button></form>${secondary}`;
        content().querySelector("form").addEventListener("submit", async event => {
            event.preventDefault();
            const button = event.currentTarget.querySelector("button[type=submit]");
            button.disabled = true;
            content().querySelector("#usAccessError").textContent = "";
            try { resolve(await handler(new FormData(event.currentTarget))); }
            catch (error) { content().querySelector("#usAccessError").textContent = error.message; button.disabled = false; }
        });
    });
    const field = (name, label, type = "text", required = true) =>
        `<label class="us-access-field"><span>${label}</span><input name="${name}" type="${type}" ${required ? "required" : ""} autocomplete="${type === "password" ? "current-password" : "off"}"></label>`;
    const finish = async () => {
        const session = await api("/api/sessions/by-device/" + encodeURIComponent(deviceId));
        const access = await api("/api/sessions/by-device/" + encodeURIComponent(deviceId) + "/access");
        if (!access.canViewStream) throw new Error("Tu cuenta no tiene permiso para visualizar esta transmisión.");
        gate.hidden = true;
        if (access.isOwner) installAdmin(session.sessionId);
        return true;
    };
    const bootstrap = async () => {
        await show("Crear propietario", "Esta es la primera cuenta administradora de Streaming Unity. Utiliza una contraseña de al menos 12 caracteres.",
            field("username", "Usuario") + field("displayName", "Nombre visible") + field("password", "Contraseña", "password"),
            "Crear cuenta", async data => {
                const payload = Object.fromEntries(data);
                if (payload.password.length < 12 || payload.password.length > 256)
                    throw new Error("La contraseña debe tener entre 12 y 256 caracteres.");
                await api("/api/auth/bootstrap", { method: "POST", body: JSON.stringify(payload) });
                return true;
            });
    };
    const login = async () => {
        await show("Iniciar sesión", "Accede con tu cuenta para entrar a esta transmisión.",
            field("username", "Usuario") + field("password", "Contraseña", "password"),
            "Iniciar sesión", async data => {
                await api("/api/auth/login", { method: "POST", body: JSON.stringify(Object.fromEntries(data)) });
                return true;
            });
    };
    const createSession = async () => {
        await show("Registrar sesión", "No existe una sesión para este emisor. Como propietario, puedes crearla.",
            field("name", "Nombre de la sesión"),
            "Crear sesión", async data => {
                await api("/api/sessions", { method: "POST", body: JSON.stringify({ deviceId, name: data.get("name") }) });
                return true;
            });
    };
    const installAdmin = sessionId => {
        if (document.getElementById("usAccessAdminButton")) return;
        const button = document.createElement("button");
        button.id = "usAccessAdminButton"; button.className = "us-access-admin-button";
        button.type = "button"; button.textContent = "Usuarios y permisos";
        document.body.appendChild(button);
        button.addEventListener("click", () => openAdmin(sessionId));
    };
    const openAdmin = async sessionId => {
        const panel = document.createElement("div"); panel.className = "us-access-admin-backdrop";
        panel.innerHTML = '<section class="us-access-admin"><header><div><small>ADMINISTRACIÓN DE SESIÓN</small><h2>Usuarios y permisos</h2></div><button type="button" class="us-access-close" aria-label="Cerrar">×</button></header><div class="us-access-members" id="usMembers">Cargando usuarios…</div><form id="usGrantForm"><h3>Autorizar operador</h3>' +
            field("username","Usuario") + field("displayName","Nombre visible") + field("password","Contraseña inicial (solo cuentas nuevas)","password",false) +
            '<label class="us-access-check"><input type="checkbox" name="canViewStream" checked> Ver transmisión</label><label class="us-access-check"><input type="checkbox" name="canViewCommandCatalog"> Ver catálogo del editor</label>' +
            '<div class="us-access-permissions"><label><input type="checkbox" name="permissions" value="editor.view"> Abrir editor remoto</label>' +
            '<label><input type="checkbox" name="permissions" value="object.place"> Colocar objetos</label><label><input type="checkbox" name="permissions" value="object.select"> Seleccionar objetos</label>' +
            '<label><input type="checkbox" name="permissions" value="object.move"> Mover objetos</label><label><input type="checkbox" name="permissions" value="object.rotate"> Rotar objetos</label>' +
            '<label><input type="checkbox" name="permissions" value="object.delete"> Eliminar objetos</label><label><input type="checkbox" name="permissions" value="topView.control"> Controlar vista de planta</label>' +
            '<label><input type="checkbox" name="permissions" value="topView.follow"> Seguir selección</label><label><input type="checkbox" name="permissions" value="camera.switch"> Cambiar cámara</label><label><input type="checkbox" name="permissions" value="stream.quality"> Cambiar calidad</label></div><div class="us-access-error" id="usGrantError"></div><button class="us-access-submit" type="submit">Guardar permisos</button></form></section>';
        document.body.appendChild(panel);
        panel.querySelector(".us-access-close").addEventListener("click", () => panel.remove());
        const refresh = async () => {
            const members = await api("/api/sessions/" + encodeURIComponent(sessionId) + "/users");
            const host = panel.querySelector("#usMembers");
            host.innerHTML = members.length ? members.map(m => `<article class="us-member"><div><b>${escapeHtml(m.displayName)}</b><small>@${escapeHtml(m.username)} · ${m.revokedAtUtc ? "Revocado" : "Autorizado"}</small><small>${escapeHtml(m.permissions.join(", ") || (m.canViewCommandCatalog ? "Solo catálogo" : "Solo vídeo"))}</small></div>${m.revokedAtUtc ? "" : `<button type="button" data-revoke="${m.userId}">Revocar</button>`}</article>`).join("") : "<p>No hay operadores asignados a esta sesión.</p>";
            host.querySelectorAll("[data-revoke]").forEach(b => b.addEventListener("click", async () => {
                if (!confirm("¿Revocar el acceso de este usuario?")) return;
                await api("/api/sessions/" + encodeURIComponent(sessionId) + "/users/" + encodeURIComponent(b.dataset.revoke), { method: "DELETE" });
                await refresh();
            }));
        };
        panel.querySelector("#usGrantForm").addEventListener("submit", async event => {
            event.preventDefault(); const form = event.currentTarget; const data = new FormData(form);
            const payload = { username:data.get("username"), displayName:data.get("displayName"), password:data.get("password"),
                canViewStream:data.has("canViewStream"), canViewCommandCatalog:data.has("canViewCommandCatalog"),
                permissions:data.getAll("permissions") };
            try {
                await api("/api/sessions/" + encodeURIComponent(sessionId) + "/users", { method:"POST", body:JSON.stringify(payload) });
                form.reset(); panel.querySelector("#usGrantError").textContent = ""; await refresh();
            } catch(error) { panel.querySelector("#usGrantError").textContent = error.message; }
        });
        refresh().catch(error => { panel.querySelector("#usMembers").textContent = error.message; });
    };
    const escapeHtml = value => String(value).replace(/[&<>"']/g, c => ({ "&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;" }[c]));
    // El botón está declarado en HTML, fuera del reproductor. El fallback cubre
    // despliegues antiguos o páginas que aún no hayan actualizado el marcado.
    const authButton = document.getElementById("usAccessLoginButton") || document.createElement("button");
    authButton.id = "usAccessLoginButton";
    authButton.className = "us-access-login-button";
    authButton.type = "button";
    authButton.textContent ||= "Iniciar sesión";
    authButton.title = "Autenticar cuenta de Streaming Unity";
    if (!authButton.isConnected) document.body.appendChild(authButton);

    let resolveReady;
    const ready = new Promise(resolve => { resolveReady = resolve; });
    let authBusy = false;
    let authCompleted = false;
    let currentUser = null;

    const showAccount = () => {
        gate.hidden = false;
        content().innerHTML = '<h1>Cuenta de Streaming Unity</h1><p class="us-access-description"></p><div class="us-access-account-actions"><button class="us-access-submit" id="usAccountLogout" type="button">Cerrar sesión</button><button class="us-access-secondary" id="usAccountClose" type="button">Volver al visor</button></div>';
        content().querySelector("p").textContent = currentUser
            ? `Sesión iniciada como ${currentUser.displayName || currentUser.username}.`
            : "Tu cuenta está autenticada.";
        content().querySelector("#usAccountClose").addEventListener("click", () => { gate.hidden = true; });
        content().querySelector("#usAccountLogout").addEventListener("click", async event => {
            const button = event.currentTarget;
            button.disabled = true;
            try {
                await api("/api/auth/logout", { method: "POST", body: "{}" });
                location.reload();
            } catch (error) {
                content().querySelector("p").textContent = error.message;
                button.disabled = false;
            }
        });
    };

    const completeAuthentication = async () => {
        const status = await api("/api/auth/bootstrap/status");
        if (status.required) await bootstrap();

        try {
            currentUser = await api("/api/auth/me");
        } catch (error) {
            if (error.status !== 401) throw error;
            await login();
            currentUser = await api("/api/auth/me");
        }

        if (deviceId) {
            let session;
            try {
                session = await api("/api/sessions/by-device/" + encodeURIComponent(deviceId));
            } catch (error) {
                if (error.status !== 404) throw error;
                await createSession();
                session = await api("/api/sessions/by-device/" + encodeURIComponent(deviceId));
            }
            const access = await api("/api/sessions/by-device/" + encodeURIComponent(deviceId) + "/access");
            if (!access.canViewStream) throw new Error("Tu cuenta no tiene permiso para visualizar esta transmisión.");
            if (access.isOwner) installAdmin(session.sessionId);
        }

        authCompleted = true;
        authButton.textContent = currentUser.displayName || currentUser.username || "Mi cuenta";
        authButton.title = "Cuenta autenticada · Pulsa para ver opciones";
        authButton.classList.add("is-authenticated");
        gate.hidden = true;
        resolveReady(true);
    };

    const showAccessError = error => {
        gate.hidden = false;
        if (!content()) {
            const host = document.createElement("div");
            host.id = "usAccessContent";
            gate.querySelector(".us-access-card")?.appendChild(host);
        }
        content().innerHTML = '<h1>No se pudo autenticar</h1><p class="us-access-description"></p><button class="us-access-submit" id="usAccessRetry" type="button">Reintentar</button><button class="us-access-secondary" id="usAccessClose" type="button">Cerrar</button>';
        content().querySelector("p").textContent = error.message || "No se pudo iniciar la autenticación.";
        content().querySelector("#usAccessRetry").addEventListener("click", () => authenticate());
        content().querySelector("#usAccessClose").addEventListener("click", () => { gate.hidden = true; });
        console.error("[Streaming Unity] Error inicializando acceso:", error);
    };

    const authenticate = async () => {
        if (authBusy) return;
        if (authCompleted) { showAccount(); return; }
        authBusy = true;
        authButton.disabled = true;
        try { await completeAuthentication(); }
        catch (error) { showAccessError(error); }
        finally { authBusy = false; authButton.disabled = false; }
    };
    authButton.addEventListener("click", authenticate);

    // Reutiliza una cookie válida sin bloquear la interfaz ni forzar un inicio de sesión.
    (async () => {
        try {
            const status = await api("/api/auth/bootstrap/status");
            if (status.required) return;
            const me = await api("/api/auth/me");
            currentUser = me;
            if (deviceId) {
                const session = await api("/api/sessions/by-device/" + encodeURIComponent(deviceId));
                const access = await api("/api/sessions/by-device/" + encodeURIComponent(deviceId) + "/access");
                if (!access.canViewStream) return;
                if (access.isOwner) installAdmin(session.sessionId);
            }
            authCompleted = true;
            authButton.textContent = me.displayName || me.username || "Mi cuenta";
            authButton.title = "Cuenta autenticada · Pulsa para ver opciones";
            authButton.classList.add("is-authenticated");
            resolveReady(true);
        } catch {
            // Sin cookie o sin autorización: el usuario puede autenticarse manualmente.
        }
    })();

    window.UnityStreamAccess = { ready, authenticate };
})();
