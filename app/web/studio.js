'use strict';
const $ = id => document.getElementById(id), host = window.chrome?.webview;
const frame = $('frame'), source = $('source'), form = $('options'), fields = form.elements;
const send = message => host?.postMessage(message);
let dirty = false, target = false, busy = false, editing = false, ready = false, offsets = [], doc, win;
let timer, version = 0, rendering = false, page = 0, keys = ['V','P','E'];
const options = () => ({
  mode:fields.mode.value, theme:fields.theme.value, font:+fields.font.value, height:+fields.height.value,
  numbers:fields.numbers.checked, clean:fields.clean.checked
});
const isPdf = () => fields.mode.value === 'pdf';
const saveSettings = () => send({type:'settings', options:options(), keys});

function notify(message, error = false) {
  $('notice').textContent = message;
  $('notice').classList.toggle('error',error);
}
function controls() {
  const noAction = busy || !offsets.length;
  $('save').disabled = $('send').disabled = noAction;
  $('action').textContent = target ? '粘贴到微信' : isPdf() ? '复制 PDF' : '复制图片';
  $('action-icon').setAttribute('href',target?'#icon-paste':'#icon-copy');
  $('length').hidden = isPdf();
  $('size').textContent = fields.font.value + ' px';
  fields.font.style.setProperty('--percent',(fields.font.value-14)*10+'%');
  $('chars').textContent = source.value.length.toLocaleString() + ' 字符';
  $('empty').hidden = !!source.value;
  $('pager').hidden = editing || offsets.length < 2;
}
function tab(edit) {
  editing = edit;
  $('edit').setAttribute('aria-pressed', edit);
  $('preview').setAttribute('aria-pressed', !edit);
  source.hidden = !edit && !!source.value;
  if (!source.hidden) source.focus({ preventScroll:true });
  controls();
}
function pageInfo() {
  if (!offsets.length) return;
  page = win.scrollY + win.innerHeight >= doc.documentElement.scrollHeight-1 ? offsets.length-1 :
    Math.max(0,offsets.findLastIndex(y=>y<=win.scrollY+45));
  $('counter').textContent = (page+1) + ' / ' + offsets.length;
  $('back').disabled = !page;
  $('forward').disabled = page+1 === offsets.length;
}
function update(delay=0) {
  version++;
  clearTimeout(timer);
  offsets = [];
  controls();
  if (!source.value.trim() || source.value.length > 400000) {
    doc?.getElementById('paper')?.replaceChildren();
    return source.value.trim() ? notify('内容超过 40 万字符，请分段处理',true) : notify('等待粘贴文字');
  }
  notify('正在排版…');
  if (ready) timer = setTimeout(draw,delay);
}
async function draw() {
  if (rendering) return;
  rendering = true;
  const revision = version, o = options(), ratio = win.scrollY / Math.max(1,doc.documentElement.scrollHeight);
  try {
    const info = await win.render({...o, text:source.value, height:isPdf()?900:o.height});
    if (version !== revision) return;
    if (info.overflow.length) return notify('第 '+info.overflow.join('、')+' 页超出纸张，请减小字号',true);
    offsets = [...doc.querySelectorAll('.sheet')].map(n=>n.offsetTop-18);
    win.scrollTo(0,ratio*doc.documentElement.scrollHeight);
    pageInfo();
    notify(offsets.length ?
      '预计生成 '+offsets.length+(isPdf()?' 页 PDF':' 张长图') : '没有可输出的内容');
  } catch { notify('排版失败，请检查原文',true); }
  finally { rendering=false; if (version!==revision) update(); else controls(); }
}
function fit() {
  const scale = Math.min(1,$('canvas').clientWidth/490);
  frame.style.cssText = 'transform:scale('+scale+');width:'+100/scale+'%;height:'+100/scale+'%';
}
function loaded() {
  if (ready || !frame.contentWindow.render) return;
  doc = frame.contentDocument; win = frame.contentWindow;
  const style = doc.createElement('style');
  style.textContent = 'html{scrollbar-width:thin;scrollbar-color:#bac8c6 transparent}body{margin:auto;background:transparent}#paper{display:flex;flex-direction:column;gap:18px;padding:18px 0}.sheet{flex:none;box-shadow:0 1px 4px #15343116,0 4px 15px #15343108;border-radius:4px}a{pointer-events:none}';
  doc.head.append(style);
  win.addEventListener('scroll',pageInfo);
  ready = true; fit(); update();
}
function setText(text) {
  dirty=false; source.value=text; source.setSelectionRange(0,0); source.scrollTop=0;
  win?.scrollTo(0,0); tab(!text); update();
}
function init({text='',options:o={},target:t=false,keys:k=keys}) {
  target=t; keys=k; busy=false;
  for (const [name,v] of Object.entries(o)) {
    const f=fields[name];
    if (f) { if (f.type==='checkbox') f.checked=v; else f.value=v; }
  }
  setText(text);
}
function action(type) {
  if (!host) return notify('请在 EasyChatShare 应用中使用此功能');
  busy=true; controls(); notify('正在生成'+(isPdf()?' PDF…':'图片…'));
  send({type,text:source.value,options:options()});
}
const letters = ['粘贴长图','粘贴 PDF','打开预览'].map((name,i)=>{
  const row=document.createElement('label');
  row.className='row';
  row.innerHTML='<span>'+name+'</span><kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <select></select>';
  $('keyrows').append(row);
  const box = row.querySelector('select');
  for(const ch of 'ABCDEFGHIJKLMNOPQRSTUVWXYZ') box.add(new Option(ch,ch));
  box.onchange=()=>{ const other=keys.indexOf(box.value); if(other>=0)keys[other]=keys[i]; keys[i]=box.value; bindKeys(); saveSettings(); };
  return box;
});
function bindKeys(){ $('keyerror').textContent=''; letters.forEach((el,i)=>el.value=keys[i]); }
$('keys').onclick=()=>{bindKeys(); $('shortcuts').showModal();};
$('defaults').onclick=()=>{keys=['V','P','E'];bindKeys();saveSettings();};
$('done').onclick=$('close').onclick=()=>$('shortcuts').close();
$('back').onclick=()=>win.scrollTo(0,offsets[page-1]);
$('forward').onclick=()=>win.scrollTo(0,offsets[page+1]);
$('edit').onclick=()=>tab(true);
$('preview').onclick=()=>tab(false);
$('save').onclick=()=>action('save');
$('send').onclick=()=>action(target?'paste':'copy');
$('example').onclick=async()=>{
  try { const r=await fetch('example.md'); if(!r.ok)throw Error(); const text=await r.text(); if (!source.value) setText(text); }
  catch { notify('未找到示例，请直接粘贴文字',true); }
};
source.oninput=e=>{ dirty=true; tab($('empty').hidden || e.inputType!=='insertFromPaste'); update(editing?160:0); };
document.onpaste=e=>{
  if(source.value || e.target===source || $('shortcuts').open) return;
  const text=e.clipboardData?.getData('text/plain');
  if (text) { e.preventDefault(); setText(text); }
};
form.oninput=()=>update(35);
form.onchange=saveSettings;
host?.addEventListener('message',({data:m})=>{
  if (m.type==='init') init(m);
  if (m.type==='refresh') {
    target=m.target;
    if (!dirty || !source.value || source.value===m.text || confirm('用剪贴板中的新内容替换正在编辑的文字？')) init(m);
    else controls();
  }
  if (m.type==='keys') { keys=m.keys;bindKeys(); }
  if (m.type==='status') {
    busy=false; controls(); notify(m.message,m.error);
    if ($('shortcuts').open) $('keyerror').textContent=m.error?m.message:'';
  }
});
new ResizeObserver(fit).observe($('canvas'));
frame.addEventListener('load',loaded);
loaded();init({});
