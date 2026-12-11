(()=>{
const $=id=>document.getElementById(id),deviceSelect=$("deviceSelect"),commandsGrid=$("commandsGrid"),historyList=$("historyList");
let socket=null,publisherId=null,selectedDevice=null,catalog=[],history=[];
const setStatus=(text,online=false)=>{$("connectionStatus").textContent=text;$("statusDot").parentElement.classList.toggle("online",online)};
const escapeHtml=value=>String(value??"").replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
async function loadDevices(){
 try{
  const response=await fetch("/api/devices",{cache:"no-store"});if(!response.ok)throw new Error("HTTP "+response.status);
  const devices=await response.json(),previous=deviceSelect.value;deviceSelect.replaceChildren();
  for(const d of devices){const id=d.id??d.deviceId??d.Id??d.DeviceId,name=d.deviceName??d.name??d.DeviceName??d.Name??id;if(!id)continue;const option=document.createElement("option");option.value=id;option.textContent=name+" · "+id;deviceSelect.append(option)}
  if(previous&&[...deviceSelect.options].some(o=>o.value===previous))deviceSelect.value=previous;
  if(!deviceSelect.options.length){const o=document.createElement("option");o.value="";o.textContent="No hay dispositivos registrados";deviceSelect.append(o)}
 }catch(error){deviceSelect.innerHTML='<option value="">No se pudieron cargar los dispositivos</option>';$("deviceHint").textContent=error.message}
}
function disconnect(){if(socket){socket.onclose=null;socket.close();socket=null}publisherId=null;selectedDevice=null;catalog=[];renderCatalog();setStatus("Desconectado");$("connectButton").textContent="Conectar"}
function connect(){
 const id=deviceSelect.value;if(!id){$("deviceHint").textContent="Selecciona un dispositivo registrado.";return}
 disconnect();selectedDevice=id;const scheme=location.protocol==="https:"?"wss:":"ws:";
 socket=new WebSocket(scheme+"//"+location.host+"/ws/signaling?role=controller&deviceId="+encodeURIComponent(id));
 setStatus("Conectando…");$("connectButton").textContent="Desconectar";
 socket.onopen=()=>setStatus("Canal de control conectado",true);
 socket.onclose=()=>{publisherId=null;setStatus("Desconectado");$("connectButton").textContent="Conectar";$("deviceHint").textContent="Se ha cerrado el canal de control."};
 socket.onerror=()=>setStatus("Error de conexión");
 socket.onmessage=event=>{let data;try{data=JSON.parse(event.data)}catch{return}
  if(data.type==="publisher_connected"){publisherId=data.publisherId;setStatus("Unity conectado",true);$("deviceHint").textContent="Emisor conectado. Esperando catálogo automático…"}
  else if(data.type==="publisher_disconnected"){publisherId=null;catalog=[];renderCatalog();setStatus("Unity desconectado");$("deviceHint").textContent="El emisor Unity se ha desconectado."}
  else if(data.type==="command_catalog"){try{const parsed=JSON.parse(data.commandCatalog||"{}");catalog=Array.isArray(parsed.commands)?parsed.commands:[];renderCatalog();$("deviceHint").textContent=catalog.length?"Catálogo recibido desde Unity.":"Unity está conectado, pero no hay métodos marcados con UnityStreamCommand."}catch{$("deviceHint").textContent="No se pudo interpretar el catálogo enviado por Unity."}}
  else if(data.type==="command_result"){const item=history.find(x=>x.id===data.commandId);if(item){item.status=data.status||"error";item.detail=data.status==="executed"?(data.result||"Ejecutado"):(data.error||"Error");renderHistory()}}
  else if(data.type==="error")$("deviceHint").textContent=data.message||"Error de señalización.";
 };
}
function renderCatalog(){
 $("commandCount").textContent=catalog.length+" comando"+(catalog.length===1?"":"s");
 commandsGrid.replaceChildren();
 if(!catalog.length){const empty=document.createElement("div");empty.className="empty panel";empty.textContent=selectedDevice?"No se han recibido comandos. Comprueba que Unity esté conectado y que haya métodos con [UnityStreamCommand].":"Conecta un dispositivo Unity para recibir el catálogo de comandos.";commandsGrid.append(empty);return}
 for(const command of catalog){
  const card=document.createElement("article");card.className="command-card";
  const title=document.createElement("div");title.innerHTML='<h3>'+escapeHtml(command.name)+'</h3><p>'+escapeHtml(command.description||"Sin descripción")+'</p><small class="command-target">'+escapeHtml(command.target||"Script Unity")+'</small>';card.append(title);
  const fields=[];
  for(const parameter of (command.parameters||[])){
   const wrap=document.createElement("div");wrap.className="parameter";const label=document.createElement("label");label.textContent=parameter.name+" · "+parameter.type;const input=document.createElement("input");input.type=parameter.type==="Boolean"||parameter.type==="bool"?"text":(["Int32","Single","Double","Int64","int","float","double","long"].includes(parameter.type)?"number":"text");input.placeholder=parameter.type==="Boolean"||parameter.type==="bool"?"true / false":"Introduce "+parameter.name;input.required=parameter.required!==false;input.dataset.parameter=parameter.name;wrap.append(label,input);card.append(wrap);fields.push(input)
  }
  const button=document.createElement("button");button.textContent="Ejecutar comando";button.disabled=!publisherId;button.addEventListener("click",()=>sendCommand(command,fields,button));card.append(button);commandsGrid.append(card)
 }
}
function sendCommand(command,fields,button){
 if(!socket||socket.readyState!==WebSocket.OPEN||!publisherId){$("deviceHint").textContent="No hay un emisor Unity conectado.";return}
 const values=fields.map(input=>input.value);
 const missing=fields.find(input=>input.required&&!input.value.trim());if(missing){missing.focus();return}
 while(values.length&&values[values.length-1].trim()===""&&!fields[values.length-1].required)values.pop();
 const id=crypto.randomUUID?crypto.randomUUID():"cmd-"+Date.now()+"-"+Math.random().toString(16).slice(2);
 const item={id,name:command.name,status:"pending",detail:"Esperando respuesta de Unity…",time:new Date()};history.unshift(item);renderHistory();
 socket.send(JSON.stringify({type:"command",targetId:publisherId,commandId:id,commandName:command.name,commandArguments:JSON.stringify({values})}));
 button.disabled=true;setTimeout(()=>{button.disabled=!publisherId},500);
}
function renderHistory(){
 historyList.replaceChildren();if(!history.length){const p=document.createElement("p");p.className="hint";p.textContent="Todavía no se han enviado comandos.";historyList.append(p);return}
 for(const item of history.slice(0,60)){const row=document.createElement("div");row.className="history-item";const time=document.createElement("small");time.textContent=item.time.toLocaleTimeString();const detail=document.createElement("div");detail.innerHTML='<strong>'+escapeHtml(item.name)+'</strong><small>'+escapeHtml(item.detail)+'</small>';const state=document.createElement("span");state.className="state "+escapeHtml(item.status);state.textContent=item.status==="executed"?"Ejecutado":item.status==="error"?"Error":"Pendiente";row.append(time,detail,state);historyList.append(row)}
}
$("refreshDevices").addEventListener("click",loadDevices);
$("connectButton").addEventListener("click",()=>socket&&socket.readyState!==WebSocket.CLOSED?disconnect():connect());
$("clearHistory").addEventListener("click",()=>{history=[];renderHistory()});
deviceSelect.addEventListener("change",()=>{if(socket)disconnect()});
loadDevices();setInterval(loadDevices,15000);
})();