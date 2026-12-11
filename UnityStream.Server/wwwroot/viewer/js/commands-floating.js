/* Centro de comandos flotante. Canal controller separado del visor WebRTC. */
(()=>{
 const $=id=>document.getElementById(id);
 const toggle=$("commandsToggle"),panel=$("commandsPanel");
 if(!toggle||!panel)return;
 const deviceId=new URLSearchParams(location.search).get("deviceId");
 const list=$("commandsList"),historyBox=$("commandsHistory"),state=$("commandsConnectionState");
 let socket=null,publisherId=null,catalog=[],history=[],connecting=false;
 const esc=value=>String(value??"").replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
 const setState=(value,online=false)=>{state.textContent=value;state.style.color=online?"#7de2b3":"#91a5bc"};
 const renderHistory=()=>{
  historyBox.replaceChildren();
  if(!history.length){const p=document.createElement("p");p.className="commands-empty";p.textContent="Todavía no hay ejecuciones.";historyBox.append(p);return}
  for(const item of history.slice(0,8)){const row=document.createElement("div");row.className="commands-history-item";const info=document.createElement("div");const strong=document.createElement("strong");strong.textContent=item.name;const small=document.createElement("small");small.textContent=item.detail;info.append(strong,small);const badge=document.createElement("span");badge.className="commands-history-state "+item.status;badge.textContent=item.status==="executed"?"Correcto":item.status==="error"?"Error":"Enviando";row.append(info,badge);historyBox.append(row)}
 };
 const renderCatalog=()=>{
  $("commandsCount").textContent=catalog.length+" comando"+(catalog.length===1?"":"s");
  list.replaceChildren();
  if(!catalog.length){const p=document.createElement("p");p.className="commands-empty";p.textContent=publisherId?"No hay métodos publicados. Añade [UnityStreamCommand] a los métodos públicos de tus scripts.":"Esperando la conexión con el emisor Unity…";list.append(p);return}
  for(const command of catalog){
   const card=document.createElement("article");card.className="commands-float-card";
   const head=document.createElement("div");head.className="commands-float-card-head";
   const title=document.createElement("strong");title.textContent=command.name;
   const desc=document.createElement("small");desc.textContent=command.description||"Sin descripción";
   const target=document.createElement("small");target.className="commands-float-target";target.textContent=command.target||"Script Unity";
   head.append(title,desc,target);card.append(head);
   const fields=document.createElement("div");fields.className="commands-float-fields";const inputs=[];
   for(const parameter of command.parameters||[]){
    const wrap=document.createElement("div");wrap.className="commands-float-field";
    const label=document.createElement("label");label.textContent=parameter.name+" · "+parameter.type;
    let input;
    if(parameter.type==="Boolean"||parameter.type==="bool"){input=document.createElement("select");for(const value of ["true","false"]){const option=document.createElement("option");option.value=value;option.textContent=value;input.append(option)}}
    else{input=document.createElement("input");input.type=["Int32","Int64","Single","Double","int","long","float","double"].includes(parameter.type)?"number":"text";input.placeholder=parameter.name}
    input.required=parameter.required!==false;wrap.append(label,input);fields.append(wrap);inputs.push(input)
   }
   card.append(fields);
   const run=document.createElement("button");run.className="commands-float-run";run.type="button";run.textContent="Ejecutar";run.disabled=!publisherId;
   run.addEventListener("click",()=>execute(command,inputs,run));card.append(run);list.append(card)
  }
 };
 const execute=(command,inputs,button)=>{
  if(!socket||socket.readyState!==WebSocket.OPEN||!publisherId){setState("Emisor no conectado");return}
  const missing=inputs.find(input=>input.required&&!input.value.trim());if(missing){missing.focus();return}
  const values=inputs.map(input=>input.value);
  while(values.length&&values[values.length-1].trim()===""&&!inputs[values.length-1].required)values.pop();
  const id=crypto.randomUUID?crypto.randomUUID():"cmd-"+Date.now()+"-"+Math.random().toString(16).slice(2);
  const item={id,name:command.name,status:"pending",detail:"Esperando respuesta de Unity…"};history.unshift(item);renderHistory();
  try{socket.send(JSON.stringify({type:"command",targetId:publisherId,commandId:id,commandName:command.name,commandArguments:JSON.stringify({values})}));button.disabled=true;setTimeout(()=>{button.disabled=!publisherId},450)}
  catch(error){item.status="error";item.detail=error.message;renderHistory()}
 };
 const connect=()=>{
  if(!deviceId){setState("Falta el identificador del dispositivo");return}
  if(socket&&(socket.readyState===WebSocket.OPEN||socket.readyState===WebSocket.CONNECTING))return;
  connecting=true;setState("Conectando con Unity…");
  const scheme=location.protocol==="https:"?"wss:":"ws:";
  socket=new WebSocket(scheme+"//"+location.host+"/ws/signaling?role=controller&deviceId="+encodeURIComponent(deviceId));
  socket.onopen=()=>{connecting=false;setState("Canal de control conectado",true)};
  socket.onclose=()=>{connecting=false;publisherId=null;catalog=[];renderCatalog();setState("Canal desconectado");};
  socket.onerror=()=>setState("Error en el canal de comandos");
  socket.onmessage=event=>{
   let data;try{data=JSON.parse(event.data)}catch{return}
   if(data.type==="publisher_connected"){publisherId=data.publisherId;setState("Unity conectado",true);renderCatalog()}
   else if(data.type==="publisher_disconnected"){publisherId=null;catalog=[];renderCatalog();setState("Emisor desconectado")}
   else if(data.type==="command_catalog"){try{const parsed=JSON.parse(data.commandCatalog||"{}");catalog=Array.isArray(parsed.commands)?parsed.commands:[];renderCatalog();setState(catalog.length?"Catálogo recibido":"Unity conectado · sin comandos",true)}catch{setState("Catálogo no válido")}}
   else if(data.type==="command_result"){const item=history.find(entry=>entry.id===data.commandId);if(item){item.status=data.status==="executed"?"executed":"error";item.detail=item.status==="executed"?(data.result||"Ejecutado correctamente"):(data.error||"Error al ejecutar");renderHistory();renderCatalog()}}
   else if(data.type==="error")setState(data.message||"Error de señalización");
  };
 };
 const open=()=>{panel.hidden=false;toggle.setAttribute("aria-expanded","true");connect()};
 const close=()=>{panel.hidden=true;toggle.setAttribute("aria-expanded","false")};
 toggle.addEventListener("click",()=>panel.hidden?open():close());
 $("commandsClose").addEventListener("click",close);
 $("commandsRefresh").addEventListener("click",()=>{
  if(socket&&socket.readyState===WebSocket.OPEN&&publisherId){
   catalog=[];renderCatalog();setState("Solicitando catálogo a Unity…");
   socket.send(JSON.stringify({type:"refresh_command_catalog",targetId:publisherId}));
   return;
  }
  if(socket&&(socket.readyState===WebSocket.OPEN||socket.readyState===WebSocket.CONNECTING))return;
  connect();
 });
 $("commandsClearHistory").addEventListener("click",()=>{history=[];renderHistory()});
 document.addEventListener("keydown",event=>{if(event.key==="Escape"&&!panel.hidden)close()});
 // Permite mover la ventana arrastrando su cabecera sin interferir con los controles internos.
 const handle=$("commandsDragHandle");let drag=null;
 handle.addEventListener("pointerdown",event=>{if(event.target.closest("button"))return;const rect=panel.getBoundingClientRect();drag={x:event.clientX-rect.left,y:event.clientY-rect.top};handle.setPointerCapture(event.pointerId)});
 handle.addEventListener("pointermove",event=>{if(!drag)return;const parent=panel.offsetParent.getBoundingClientRect();const left=Math.max(0,Math.min(parent.width-panel.offsetWidth,event.clientX-parent.left-drag.x));const top=Math.max(0,Math.min(parent.height-panel.offsetHeight,event.clientY-parent.top-drag.y));panel.style.left=left+"px";panel.style.top=top+"px";panel.style.right="auto"});
 const endDrag=()=>{drag=null};handle.addEventListener("pointerup",endDrag);handle.addEventListener("pointercancel",endDrag);
 renderCatalog();renderHistory();
})();
