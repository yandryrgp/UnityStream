/* Centro de comandos flotante: catálogo escalable, paginado y sin tocar WebRTC. */
(()=>{
 const $=id=>document.getElementById(id);
 const toggle=$("commandsToggle"),panel=$("commandsPanel");
 if(!toggle||!panel)return;
 const list=$("commandsList"),state=$("commandsConnectionState");
 const search=$("commandsSearch");
 const pageInfo=$("commandsPageInfo"),prev=$("commandsPrev"),next=$("commandsNext"),pageSize=$("commandsPageSize");
 let publisherId=null,catalog=[],page=0,filtered=[];
 const PAGE_DEFAULT=25;
 const channel=()=>window.UnityStreamViewerChannel;
 const esc=value=>String(value??"").replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
 const setState=(value,online=false)=>{state.textContent=value;state.style.color=online?"#7de2b3":"#91a5bc"};
 const normalize=value=>String(value??"").toLocaleLowerCase("es");
 const commandKey=command=>String(command.name||"")+"::"+String(command.target||"");
 const buildFiltered=()=>{
  const query=normalize(search.value);
  filtered=catalog.map((command,index)=>({command,index})).filter(({command})=>{
   if(!query)return true;
   const params=(command.parameters||[]).map(p=>p.name+" "+p.type).join(" ");
   return normalize([command.name,command.description,params].join(" ")).includes(query);
  }).sort((a,b)=>String(a.command.name||"").localeCompare(String(b.command.name||""),"es",{sensitivity:"base"}));
  const maxPage=Math.max(0,Math.ceil(filtered.length/Number(pageSize.value||PAGE_DEFAULT))-1);
  page=Math.min(page,maxPage);
 };
 const makeParameterForm=(command,index)=>{
  const form=document.createElement("form");form.className="commands-table-parameters";form.addEventListener("submit",event=>{event.preventDefault();const run=form.querySelector("[data-run]");if(run)execute(command,index,run)});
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
  const run=document.createElement("button");run.className="commands-float-run";run.type="submit";run.textContent="Ejecutar comando";run.disabled=!publisherId;run.dataset.run=String(index);
  actions.append(run);form.append(actions);
  return form;
 };

 const configOverlay=document.createElement("div");configOverlay.className="commands-config-overlay";configOverlay.hidden=true;
 const configDialog=document.createElement("section");configDialog.className="commands-config-dialog";configDialog.setAttribute("role","dialog");configDialog.setAttribute("aria-modal","true");configDialog.setAttribute("aria-labelledby","commandsConfigTitle");
 const configHeader=document.createElement("header");configHeader.className="commands-config-header";
 const configTitle=document.createElement("strong");configTitle.id="commandsConfigTitle";configTitle.textContent="Configurar comando";
 const configClose=document.createElement("button");configClose.type="button";configClose.className="commands-config-close";configClose.textContent="×";configClose.setAttribute("aria-label","Cerrar");
 configHeader.append(configTitle,configClose);configDialog.append(configHeader);configOverlay.append(configDialog);document.body.append(configOverlay);
 const closeConfig=()=>{configOverlay.hidden=true;configDialog.querySelector(".commands-table-parameters")?.remove()};
 const openConfig=(command,index)=>{configTitle.textContent=command.name||"Configurar comando";configDialog.querySelector(".commands-table-parameters")?.remove();configDialog.append(makeParameterForm(command,index));configOverlay.hidden=false;configDialog.querySelector("input,select")?.focus()};
 configClose.addEventListener("click",closeConfig);configOverlay.addEventListener("click",event=>{if(event.target===configOverlay)closeConfig()});

 const renderCatalog=()=>{
  $("commandsCount").textContent=catalog.length.toLocaleString("es")+" comando"+(catalog.length===1?"":"s");
  buildFiltered();list.replaceChildren();
  if(!catalog.length){const p=document.createElement("p");p.className="commands-empty";p.textContent=publisherId?"No hay comandos disponibles.":"Esperando la conexión con Unity…";list.append(p);pageInfo.textContent="0 resultados";prev.disabled=next.disabled=true;return}
  if(!filtered.length){const p=document.createElement("p");p.className="commands-empty";p.textContent="No hay comandos que coincidan con la búsqueda o el filtro.";list.append(p);pageInfo.textContent="0 resultados";prev.disabled=next.disabled=true;return}
  const size=Number(pageSize.value||PAGE_DEFAULT),start=page*size,end=Math.min(start+size,filtered.length);
  const table=document.createElement("table");table.className="commands-table";
  const thead=document.createElement("thead"),headRow=document.createElement("tr");
  for(const label of ["Comando","Descripción","Acción"]){const th=document.createElement("th");th.textContent=label;headRow.append(th)}
  thead.append(headRow);table.append(thead);
  const tbody=document.createElement("tbody");
  for(const {command,index} of filtered.slice(start,end)){
   const hasParameters=(command.parameters||[]).length>0,row=document.createElement("tr");row.className="commands-table-row";
const nameCell=document.createElement("td");nameCell.className="commands-table-name";const nameText=document.createElement("strong");nameText.textContent=command.name||"Comando sin nombre";nameCell.append(nameText);
   const description=document.createElement("td");description.textContent=command.description||"Sin descripción";
   const action=document.createElement("td");const actionButton=document.createElement("button");actionButton.type="button";actionButton.className=hasParameters?"commands-table-expand":"commands-float-run";actionButton.dataset[hasParameters?"configure":"run"]=String(index);actionButton.textContent=hasParameters?"Configurar":"Ejecutar";actionButton.disabled=!publisherId;action.append(actionButton);
   row.append(nameCell,description,action);tbody.append(row);

  }
  table.append(tbody);list.append(table);
  pageInfo.textContent=(start+1).toLocaleString("es")+"–"+end.toLocaleString("es")+" de "+filtered.length.toLocaleString("es")+" comandos";
  prev.disabled=page===0;next.disabled=end>=filtered.length;
 };
 const execute=(command,index,button)=>{
  if(!channel()?.isOpen()||!publisherId){setState("Canal del visor desconectado");return}
  const detail=button.closest(".commands-config-dialog")?.querySelector(".commands-table-parameters")||button.closest(".commands-table-parameters");
  const inputs=[...(detail?.querySelectorAll("[data-parameter]")||[])];
  const missing=inputs.find(input=>input.required&&!input.value.trim());if(missing){missing.focus();return}
  const values=inputs.map(input=>input.value);
  while(values.length&&values[values.length-1].trim()===""&&!inputs[values.length-1].required)values.pop();
  const id=crypto.randomUUID?crypto.randomUUID():"cmd-"+Date.now()+"-"+Math.random().toString(16).slice(2);

  try{
   if(!channel().send({type:"command",targetId:publisherId,commandId:id,commandName:command.name,commandArguments:JSON.stringify({values})})){
    setState("No se pudo enviar: señalización desconectada.");return;
   }
   // Ejecutar no consume ni bloquea el comando: puede lanzarse tantas veces como sea necesario.
   setState("Comando enviado a Unity",true);
   if(button.dataset.run!==undefined){button.disabled=false;button.textContent="Ejecutar comando"}
   closeConfig();
  }catch(error){setState("Error al enviar: "+error.message)}
 };
 list.addEventListener("click",event=>{
  const configure=event.target.closest("[data-configure]");
  if(configure){const index=Number(configure.dataset.configure),command=catalog[index];if(command)openConfig(command,index);return}
  const run=event.target.closest("[data-run]");
  if(run){const index=Number(run.dataset.run),command=catalog[index];if(command)execute(command,index,run)}
 });
 const syncChannel=()=>{
  const api=channel();
  if(!api?.isOpen()){publisherId=null;catalog=[];renderCatalog();setState("Esperando señalización del visor…");return}
  publisherId=api.getPublisherId()||null;
  if(publisherId)setState("Unity conectado · canal compartido",true);else setState("Esperando al emisor Unity…");
  renderCatalog();
 };
 window.addEventListener("unitystream:signaling-message",event=>{
  const data=event.detail||{};
  if(data.type==="publisher_connected"){publisherId=data.publisherId||null;setState("Unity conectado · canal compartido",true);renderCatalog()}
  else if(data.type==="publisher_disconnected"){publisherId=null;catalog=[];renderCatalog();setState("Emisor desconectado")}
  else if(data.type==="command_catalog"){try{const parsed=JSON.parse(data.commandCatalog||"{}");catalog=Array.isArray(parsed.commands)?parsed.commands:[];page=0;renderCatalog();setState(catalog.length?"Catálogo recibido":"Unity conectado · sin comandos",true)}catch{setState("Catálogo no válido")}}
  else if(data.type==="command_result"){setState(data.status==="executed"?(data.result||"Comando ejecutado correctamente"):(data.error||"Error al ejecutar el comando"),data.status==="executed")}
  else if(data.type==="error")setState(data.message||"Error de señalización");
 });
 const connect=()=>syncChannel();
 const open=()=>{panel.hidden=false;toggle.setAttribute("aria-expanded","true");connect()};
 const close=()=>{panel.hidden=true;toggle.setAttribute("aria-expanded","false")};
 toggle.addEventListener("click",()=>panel.hidden?open():close());
 $("commandsClose").addEventListener("click",close);
 $("commandsRefresh").addEventListener("click",()=>{
  if(channel()?.isOpen()&&publisherId){
   catalog=[];renderCatalog();setState("Solicitando catálogo a Unity…");
   if(!channel().send({type:"refresh_command_catalog",targetId:publisherId})){setState("No se pudo enviar la solicitud. Comprueba la señalización.");return}
   setState("Solicitud enviada a Unity…");return;
  }
  connect();
 });
 search.addEventListener("input",()=>{page=0;renderCatalog()});
 pageSize.addEventListener("change",()=>{page=0;renderCatalog()});
 prev.addEventListener("click",()=>{page=Math.max(0,page-1);renderCatalog()});
 next.addEventListener("click",()=>{page++;renderCatalog()});
 document.addEventListener("keydown",event=>{if(event.key==="Escape"){closeConfig();if(!panel.hidden)close()}});
 const handle=$("commandsDragHandle");let drag=null;
 handle.addEventListener("pointerdown",event=>{if(event.target.closest("button"))return;const rect=panel.getBoundingClientRect();drag={x:event.clientX-rect.left,y:event.clientY-rect.top};handle.setPointerCapture(event.pointerId)});
 handle.addEventListener("pointermove",event=>{if(!drag)return;const parent=panel.offsetParent.getBoundingClientRect();const left=Math.max(0,Math.min(parent.width-panel.offsetWidth,event.clientX-parent.left-drag.x));const top=Math.max(0,Math.min(parent.height-panel.offsetHeight,event.clientY-parent.top-drag.y));panel.style.left=left+"px";panel.style.top=top+"px";panel.style.right="auto"});
 const endDrag=()=>{drag=null};handle.addEventListener("pointerup",endDrag);handle.addEventListener("pointercancel",endDrag);
 renderCatalog();window.addEventListener("load",syncChannel,{once:true});setTimeout(syncChannel,0);
})();