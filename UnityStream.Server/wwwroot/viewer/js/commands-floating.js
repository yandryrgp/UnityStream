/* Centro de comandos flotante: catálogo escalable, paginado y sin tocar WebRTC. */
(()=>{
 const $=id=>document.getElementById(id);
 const toggle=$("commandsToggle"),panel=$("commandsPanel");
 if(!toggle||!panel)return;
 const list=$("commandsList"),historyBox=$("commandsHistory"),state=$("commandsConnectionState");
 const search=$("commandsSearch"),targetFilter=$("commandsTargetFilter");
 const pageInfo=$("commandsPageInfo"),prev=$("commandsPrev"),next=$("commandsNext"),pageSize=$("commandsPageSize");
 let publisherId=null,catalog=[],history=[],page=0,expanded=new Set(),filtered=[];
 const PAGE_DEFAULT=25;
 const channel=()=>window.UnityStreamViewerChannel;
 const esc=value=>String(value??"").replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
 const setState=(value,online=false)=>{state.textContent=value;state.style.color=online?"#7de2b3":"#91a5bc"};
 const normalize=value=>String(value??"").toLocaleLowerCase("es");
 const commandKey=command=>String(command.name||"")+"::"+String(command.target||"");
 const renderHistory=()=>{
  historyBox.replaceChildren();
  if(!history.length){const p=document.createElement("p");p.className="commands-empty";p.textContent="Todavía no hay ejecuciones.";historyBox.append(p);return}
  for(const item of history.slice(0,8)){const row=document.createElement("div");row.className="commands-history-item";const info=document.createElement("div");const strong=document.createElement("strong");strong.textContent=item.name;const small=document.createElement("small");small.textContent=item.detail;info.append(strong,small);const badge=document.createElement("span");badge.className="commands-history-state "+item.status;badge.textContent=item.status==="executed"?"Correcto":item.status==="error"?"Error":"Enviando";row.append(info,badge);historyBox.append(row)}
 };
 const updateTargets=()=>{
  const selected=targetFilter.value;
  const targets=[...new Set(catalog.map(c=>c.target||"Script Unity"))].sort((a,b)=>a.localeCompare(b,"es"));
  targetFilter.replaceChildren();
  const all=document.createElement("option");all.value="";all.textContent="Todos los scripts";targetFilter.append(all);
  for(const target of targets){const option=document.createElement("option");option.value=target;option.textContent=target;targetFilter.append(option)}
  targetFilter.value=targets.includes(selected)?selected:"";
 };
 const buildFiltered=()=>{
  const query=normalize(search.value),target=targetFilter.value;
  filtered=catalog.map((command,index)=>({command,index})).filter(({command})=>{
   if(target&&(command.target||"Script Unity")!==target)return false;
   if(!query)return true;
   const params=(command.parameters||[]).map(p=>p.name+" "+p.type).join(" ");
   return normalize([command.name,command.description,command.target,params].join(" ")).includes(query);
  }).sort((a,b)=>String(a.command.name||"").localeCompare(String(b.command.name||""),"es",{sensitivity:"base"}));
  const maxPage=Math.max(0,Math.ceil(filtered.length/Number(pageSize.value||PAGE_DEFAULT))-1);
  page=Math.min(page,maxPage);
 };
 const makeParameterForm=(command,index)=>{
  const form=document.createElement("div");form.className="commands-table-parameters";
  const title=document.createElement("strong");title.textContent="Parámetros del comando";form.append(title);
  const fields=document.createElement("div");fields.className="commands-float-fields";
  for(const parameter of command.parameters||[]){
   const wrap=document.createElement("div");wrap.className="commands-float-field";
   const label=document.createElement("label");label.textContent=parameter.name+" · "+parameter.type+(parameter.required===false?" · opcional":"");
   let input;
   if(parameter.type==="Boolean"||parameter.type==="bool"){input=document.createElement("select");for(const value of ["true","false"]){const option=document.createElement("option");option.value=value;option.textContent=value==="true"?"Verdadero":"Falso";input.append(option)}}
   else{input=document.createElement("input");input.type=["Int32","Int64","Single","Double","int","long","float","double"].includes(parameter.type)?"number":"text";if(["Single","Double","float","double"].includes(parameter.type))input.step="any";input.placeholder=parameter.name}
   input.dataset.parameter=parameter.name;input.required=parameter.required!==false;
   wrap.append(label,input);fields.append(wrap);
  }
  form.append(fields);
  const actions=document.createElement("div");actions.className="commands-table-actions";
  const run=document.createElement("button");run.className="commands-float-run";run.type="button";run.textContent="Ejecutar comando";run.disabled=!publisherId;run.dataset.run=String(index);
  actions.append(run);form.append(actions);
  return form;
 };
 const renderCatalog=()=>{
  $("commandsCount").textContent=catalog.length.toLocaleString("es")+" comando"+(catalog.length===1?"":"s");
  buildFiltered();list.replaceChildren();
  if(!catalog.length){const p=document.createElement("p");p.className="commands-empty";p.textContent=publisherId?"No hay métodos publicados. Añade [UnityStreamCommand] a los métodos públicos de tus scripts.":"Esperando la conexión con el emisor Unity…";list.append(p);pageInfo.textContent="0 resultados";prev.disabled=next.disabled=true;return}
  if(!filtered.length){const p=document.createElement("p");p.className="commands-empty";p.textContent="No hay comandos que coincidan con la búsqueda o el filtro.";list.append(p);pageInfo.textContent="0 resultados";prev.disabled=next.disabled=true;return}
  const size=Number(pageSize.value||PAGE_DEFAULT),start=page*size,end=Math.min(start+size,filtered.length);
  const table=document.createElement("table");table.className="commands-table";
  const thead=document.createElement("thead"),headRow=document.createElement("tr");
  for(const label of ["Comando","Descripción","Script / objeto","Parámetros","Acción"]){const th=document.createElement("th");th.textContent=label;headRow.append(th)}
  thead.append(headRow);table.append(thead);
  const tbody=document.createElement("tbody");
  for(const {command,index} of filtered.slice(start,end)){
   const key=commandKey(command),isExpanded=expanded.has(key),row=document.createElement("tr");row.className="commands-table-row";
   const name=document.createElement("td");name.className="commands-table-name";const nameText=document.createElement("strong");nameText.textContent=command.name||"Comando sin nombre";const id=document.createElement("small");id.textContent="#"+(index+1);name.append(nameText,id);
   const description=document.createElement("td");description.textContent=command.description||"Sin descripción";
   const target=document.createElement("td");target.className="commands-table-target";target.textContent=command.target||"Script Unity";
   const params=document.createElement("td");const count=(command.parameters||[]).length;params.textContent=count?count+" parámetro"+(count===1?"":"s"):"Sin parámetros";
   const action=document.createElement("td");const expand=document.createElement("button");expand.type="button";expand.className="commands-table-expand";expand.dataset.expand=key;expand.textContent=isExpanded?"Cerrar":"Configurar";action.append(expand);
   row.append(name,description,target,params,action);tbody.append(row);
   if(isExpanded){const detailRow=document.createElement("tr");detailRow.className="commands-table-detail";const cell=document.createElement("td");cell.colSpan=5;cell.append(makeParameterForm(command,index));detailRow.append(cell);tbody.append(detailRow)}
  }
  table.append(tbody);list.append(table);
  pageInfo.textContent=(start+1).toLocaleString("es")+"–"+end.toLocaleString("es")+" de "+filtered.length.toLocaleString("es")+" comandos";
  prev.disabled=page===0;next.disabled=end>=filtered.length;
 };
 const execute=(command,index,button)=>{
  if(!channel()?.isOpen()||!publisherId){setState("Canal del visor desconectado");return}
  const detail=button.closest(".commands-table-parameters");
  const inputs=[...detail.querySelectorAll("[data-parameter]")];
  const missing=inputs.find(input=>input.required&&!input.value.trim());if(missing){missing.focus();return}
  const values=inputs.map(input=>input.value);
  while(values.length&&values[values.length-1].trim()===""&&!inputs[values.length-1].required)values.pop();
  const id=crypto.randomUUID?crypto.randomUUID():"cmd-"+Date.now()+"-"+Math.random().toString(16).slice(2);
  const item={id,name:command.name,status:"pending",detail:"Esperando respuesta de Unity…"};history.unshift(item);renderHistory();
  try{
   if(!channel().send({type:"command",targetId:publisherId,commandId:id,commandName:command.name,commandArguments:JSON.stringify({values})})){
    item.status="error";item.detail="No se pudo enviar: señalización desconectada.";renderHistory();return;
   }
   button.disabled=true;button.textContent="Enviado";
   setTimeout(()=>{if(button.isConnected){button.disabled=!publisherId;button.textContent="Ejecutar comando"}},700);
  }catch(error){item.status="error";item.detail=error.message;renderHistory()}
 };
 list.addEventListener("click",event=>{
  const expand=event.target.closest("[data-expand]");
  if(expand){const key=expand.dataset.expand;expanded.has(key)?expanded.delete(key):expanded.add(key);renderCatalog();return}
  const run=event.target.closest("[data-run]");
  if(run){const index=Number(run.dataset.run),command=catalog[index];if(command)execute(command,index,run)}
 });
 const syncChannel=()=>{
  const api=channel();
  if(!api?.isOpen()){publisherId=null;catalog=[];expanded.clear();updateTargets();renderCatalog();setState("Esperando señalización del visor…");return}
  publisherId=api.getPublisherId()||null;
  if(publisherId)setState("Unity conectado · canal compartido",true);else setState("Esperando al emisor Unity…");
  renderCatalog();
 };
 window.addEventListener("unitystream:signaling-message",event=>{
  const data=event.detail||{};
  if(data.type==="publisher_connected"){publisherId=data.publisherId||null;setState("Unity conectado · canal compartido",true);renderCatalog()}
  else if(data.type==="publisher_disconnected"){publisherId=null;catalog=[];expanded.clear();updateTargets();renderCatalog();setState("Emisor desconectado")}
  else if(data.type==="command_catalog"){try{const parsed=JSON.parse(data.commandCatalog||"{}");catalog=Array.isArray(parsed.commands)?parsed.commands:[];expanded.clear();updateTargets();page=0;renderCatalog();setState(catalog.length?"Catálogo recibido":"Unity conectado · sin comandos",true)}catch{setState("Catálogo no válido")}}
  else if(data.type==="command_result"){const item=history.find(entry=>entry.id===data.commandId);if(item){item.status=data.status==="executed"?"executed":"error";item.detail=item.status==="executed"?(data.result||"Ejecutado correctamente"):(data.error||"Error al ejecutar");renderHistory()}}
  else if(data.type==="error")setState(data.message||"Error de señalización");
 });
 const connect=()=>syncChannel();
 const open=()=>{panel.hidden=false;toggle.setAttribute("aria-expanded","true");connect()};
 const close=()=>{panel.hidden=true;toggle.setAttribute("aria-expanded","false")};
 toggle.addEventListener("click",()=>panel.hidden?open():close());
 $("commandsClose").addEventListener("click",close);
 $("commandsRefresh").addEventListener("click",()=>{
  if(channel()?.isOpen()&&publisherId){
   catalog=[];expanded.clear();updateTargets();renderCatalog();setState("Solicitando catálogo a Unity…");
   if(!channel().send({type:"refresh_command_catalog",targetId:publisherId})){setState("No se pudo enviar la solicitud. Comprueba la señalización.");return}
   setState("Solicitud enviada a Unity…");return;
  }
  connect();
 });
 search.addEventListener("input",()=>{page=0;renderCatalog()});
 targetFilter.addEventListener("change",()=>{page=0;renderCatalog()});
 pageSize.addEventListener("change",()=>{page=0;renderCatalog()});
 prev.addEventListener("click",()=>{page=Math.max(0,page-1);renderCatalog()});
 next.addEventListener("click",()=>{page++;renderCatalog()});
 $("commandsClearHistory").addEventListener("click",()=>{history=[];renderHistory()});
 document.addEventListener("keydown",event=>{if(event.key==="Escape"&&!panel.hidden)close()});
 const handle=$("commandsDragHandle");let drag=null;
 handle.addEventListener("pointerdown",event=>{if(event.target.closest("button"))return;const rect=panel.getBoundingClientRect();drag={x:event.clientX-rect.left,y:event.clientY-rect.top};handle.setPointerCapture(event.pointerId)});
 handle.addEventListener("pointermove",event=>{if(!drag)return;const parent=panel.offsetParent.getBoundingClientRect();const left=Math.max(0,Math.min(parent.width-panel.offsetWidth,event.clientX-parent.left-drag.x));const top=Math.max(0,Math.min(parent.height-panel.offsetHeight,event.clientY-parent.top-drag.y));panel.style.left=left+"px";panel.style.top=top+"px";panel.style.right="auto"});
 const endDrag=()=>{drag=null};handle.addEventListener("pointerup",endDrag);handle.addEventListener("pointercancel",endDrag);
 renderCatalog();renderHistory();window.addEventListener("load",syncChannel,{once:true});setTimeout(syncChannel,0);
})();