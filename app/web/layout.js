'use strict';
const paper = document.getElementById('paper');
const make = (tag, cls = '') => Object.assign(document.createElement(tag), { className: cls });
const escapeText = value => Object.assign(make('span'), { textContent:value }).innerHTML;
paper.addEventListener('click', e => { if (e.target.closest('a')) e.preventDefault(); });

// Parse TeX before Markdown strips backslashes. Never run raw HTML from a clipboard.
const md = new marked.Marked({
  breaks:true,
  renderer:{
    html:({text,block}) => block ? '<pre>' + escapeText(text) + '</pre>' : /^<br\s*\/?>$/i.test(text) ? '<br>' : escapeText(text),
    link:({text, href}) => /^sandbox:/i.test(href) ? '<a class="sandbox">' + escapeText(text) + '</a>' : false,
    image:({text, href}) => '<a href="' + escapeText(href).replaceAll('"','&quot;') + '">〔' + escapeText(text || '图片') + '〕</a>',
    checkbox:({checked}) => checked ? '☑ ' : '☐ '
  },
  extensions:[{
    name:'tex', level:'inline',
    start:src => src.search(/\\[[(]|\$/),
    tokenizer(src) {
      const m = /^(?:\$\$([\s\S]+?)\$\$|\\\[([\s\S]+?)\\\]|\\\((.+?)\\\)|\$(?!\s)((?:\\.|[^\n$\\])+?)(?<!\s)\$(?!\d))/.exec(src);
      if (m) return { type:'tex', raw:m[0], tex:m[1]||m[2]||m[3]||m[4], display:!!(m[1]||m[2]) };
    },
    renderer: t => '<span class="' + (t.display ? 'display' : 'math') + '">' + escapeText(t.tex) + '</span>'
  }]
});

function parse(text, clean) {
  const doc = DOMPurify.sanitize(md.parse(text), {
    RETURN_DOM_FRAGMENT:true, ALLOWED_ATTR:['href','start','class'], ALLOW_DATA_ATTR:false,
    ALLOWED_TAGS:'p h1 h2 h3 h4 h5 h6 strong em del span a hr br ul ol li blockquote pre code table thead tbody tr th td'.split(' ')
  });
  if (clean) {
    const w = document.createTreeWalker(doc, NodeFilter.SHOW_TEXT);
    while (w.nextNode()) if (!w.currentNode.parentElement?.closest('code,.math,.display')) {
      w.currentNode.data = w.currentNode.data.replace(/:chatgpt-content-reference\{[^}]*\}|:contentReference\[oaicite:\d+\]\{[^}]*\}|\uE200.*?\uE201/g, '');
    }
  }
  for (const a of doc.querySelectorAll('a')) {
    const href = a.getAttribute('href') || '';
    if (!/^https?:\/\//i.test(href) || !URL.canParse(href)) {
      a.replaceWith(...(clean && a.className==='sandbox' ? [] : a.childNodes));
    } else if (clean && href.includes('utm_')) {
      const u = new URL(href);
      for (const key of [...u.searchParams.keys()]) if (key.startsWith('utm_')) u.searchParams.delete(key);
      a.href = u.href;
      if (a.previousSibling && !a.nextSibling) a.className = 'cite';
    }
  }
  for (const el of doc.querySelectorAll('.math,.display')) {
    katex.render(el.textContent, el, { displayMode:el.className === 'display', output:'html',
      trust:false, throwOnError:false, maxSize:20, maxExpand:500, strict:'ignore' });
  }
  for (const c of doc.querySelectorAll('pre code')) {
    const language = c.className.slice(9);
    if (window.hljs?.getLanguage(language) && c.textContent.length < 20000)
      c.innerHTML = hljs.highlight(c.textContent, { language }).value;
  }
  return doc;
}

// Each top-level list item and table row is a possible page boundary.
function tableRows(table) {
  const [head, ...rows] = [...table.rows], keys = [...head.cells];
  const chars = s => s.replace(/[^\x00-\x7f]/g,'xx').length / 2;
  const widths = keys.map((key,i) => Math.max(3, chars(key.textContent), ...rows.map(row => chars(row.cells[i].textContent))));
  const fits = widths.reduce((sum,w)=>sum+w+1,0) * parseFloat(document.body.style.fontSize)*.94 <= 404;
  const wide = keys.length > 3 ? !fits : keys.length === 3 && Math.max(...widths)>23;
  const cols = widths.map(w => Math.min(10, Math.sqrt(w)*2.5) + 'fr').join(' ');
  const fields = (row, cls) => {
    const node = make('div',cls);
    for (const cell of row.cells) {
      const data = make('div');
      data.append(...cell.childNodes);
      node.append(data);
    }
    return node;
  };
  const labels = fields(head,'keys');
  return rows.map((row,i) => {
    const item = make('div',wide ? 'entry' : 'record' + (i ? ' more' : '') + (i%2 ? ' odd' : ''));
    if (wide) {
      [...row.cells].forEach((cell,j) => {
        const line = make('div'), value = make('div');
        value.append(...cell.childNodes);
        const key = labels.children[j].cloneNode(true);
        if (j || key.querySelector('a') || !/^(项目|名称|项目名称|item|name|#)?$/i.test(key.textContent.trim())) {
          key.className = 'label';
          line.append(key);
        }
        line.append(value);
        item.append(line);
      });
    } else {
      item.style.setProperty('--cols',cols);
      item.append(labels.cloneNode(true),fields(row,'values'));
    }
    return item;
  });
}

function normalize(doc) {
  for (const el of [...doc.children]) {
    if (el.matches('table') && el.rows.length > 1) el.replaceWith(...tableRows(el));
    else if (el.matches('ol,ul')) {
      el.replaceWith(...[...el.children].map((li,i) => {
        const list = make(el.tagName,i ? 'more' : '');
        if (el.tagName === 'OL') {
          list.start = el.start + i;
          if (list.start >= 100) list.style.paddingLeft = (String(list.start).length * .62 + .7)+'em';
        }
        list.append(li);
        return list;
      }));
    } else if (!el.matches('hr') && !el.textContent.trim()) el.remove();
  }
}

// Split only oversized passages. Range.cloneContents keeps links, styles and code spans.
function splitTall(el, limit) {
  while (el.offsetHeight > limit) {
    const walker = document.createTreeWalker(el,NodeFilter.SHOW_TEXT), runs = [];
    let size = 0;
    while (walker.nextNode()) {
      const node = walker.currentNode;
      if (node.length) runs.push({node, end:size += node.length});
    }
    const cut = (n, right = false) => {
      const {node,end} = runs.find(r => r.end >= n);
      let pos = node.length - (end - n);
      if (/[\uDC00-\uDFFF]/.test(node.data[pos])) pos--;
      const r = document.createRange();
      r.selectNodeContents(el);
      const math = node.parentElement.closest('.math,.display');
      if (math) right ? r.setStartBefore(math) : r.setEndBefore(math);
      else if (right) r.setStart(node,pos); else r.setEnd(node,pos);
      const copy = el.cloneNode(false);
      copy.append(r.cloneContents());
      return copy;
    };
    let lo = 0, hi = size;
    while (hi-lo>1) {
      const mid = (lo+hi)>>1, part = cut(mid);
      el.before(part);
      if (part.offsetHeight <= limit-1) lo = mid; else hi = mid;
      part.remove();
    }
    if (!lo) break;
    const first = cut(lo), rest = cut(lo,true);
    if (!first.textContent || rest.textContent.length >= size) break;
    el.replaceWith(first,rest);
    el = rest;
  }
}

const heading = 'h1,h2,h3,h4,h5,h6,hr';
function paginate(stage, limit) {
  for (const el of [...stage.children]) if (el.offsetHeight > limit) splitTall(el,limit);
  const blocks = [];
  let head = 0;
  for (const el of stage.children) {
    if (el.matches('.record:not(.more)')) head = el.firstChild.getBoundingClientRect().height;
    blocks.push({ el, h:el.getBoundingClientRect().height, gap:parseFloat(getComputedStyle(el).marginTop),
      extra:el.matches('.record.more') ? head : 0, keep:el.matches(heading) ||
      /[：:]$/.test(el.textContent.trim()) || (el.matches('p:has(> strong:only-child)') && el.childNodes.length===1 && !el.nextElementSibling?.matches(heading)) });
  }
  // Prefer full pages, sections that start together, and an even final pair.
  const best = [{cost:0}];
  for (let i=0; i<blocks.length; i++) {
    let used = blocks[i].extra;
    for (let j=i; j<blocks.length; j++) {
      const b = blocks[j];
      used += b.h + (j===i ? 0 : b.gap);
      if (used > limit && j>i) break;
      const next = blocks[j+1]?.el;
      const penalty = !next ? 0 : b.keep ? 4 : next.matches(heading) ? 0 :
        !next.matches('.more') ? .035 : (!b.el.matches('.more') || !blocks[j+2]?.el.matches('.more')) ? .34 : .12;
      const cost = best[i].cost + 1 + ((limit-used)/limit)**2 + penalty;
      if (!best[j+1] || cost < best[j+1].cost) best[j+1] = {cost, start:i, used};
    }
  }
  const pages = [];
  for (let end=blocks.length; end;) {
    const {start,used} = best[end];
    pages.push({used, nodes:blocks.slice(start,end).map(b=>b.el)});
    end = start;
  }
  return pages.reverse();
}

window.render = async ({text, font=18, mode='image', height=2400, numbers=true, theme='light', clean=true}) => {
  const start = performance.now(), pdf = mode==='pdf', pad = numbers ? 74 : 44;
  height = Math.max(340, Math.round(height));
  document.documentElement.classList.toggle('dark',theme==='dark');
  document.body.style.fontSize = font+'px';
  document.getElementById('paperSize').textContent = '@page{margin:0;size:450px '+height+'px}';
  const doc = parse(text,clean), stage = make('section','sheet');
  normalize(doc);
  stage.append(doc);
  paper.replaceChildren(stage);
  const formulas = stage.querySelectorAll('.katex');
  if (formulas.length) {
    void stage.offsetHeight;
    await document.fonts.ready;
    for (const f of formulas) {
      const box = f.closest('p,li,blockquote,.values > div,.keys > div,.entry > div > div');
      const max = box ? box.clientWidth - parseFloat(getComputedStyle(box).paddingLeft)*2 : 404;
      const width = f.getBoundingClientRect().width;
      if (width > max-1) f.style.fontSize = 1.07*(max-1)/width+'em';
    }
  }
  const chunks = paginate(stage,height-pad-1);
  const pages = [], sheets = [];
  let y = 0;
  chunks.forEach(({nodes,used},i) => {
    const sheet = make('section','sheet');
    const h = pdf ? height : Math.min(height,Math.ceil((used + (chunks.length>1 ? pad : 44))/5)*5);
    sheet.style.height = h+'px';
    if (nodes.length>1 && nodes[0].matches('hr')) nodes.shift();
    sheet.append(...nodes);
    if (numbers && chunks.length>1) {
      const footer = make('footer');
      footer.textContent = [i+1,chunks.length].map(n=>String(n).padStart(2,'0')).join('  /  ');
      sheet.append(footer);
    }
    pages.push({x:0,y,width:450,height:h});
    sheets.push(sheet);
    y += h;
  });
  paper.replaceChildren(...sheets);
  window.scrollTo(0,0);
  const overflow = pages.flatMap((p,i) => sheets[i].scrollWidth > 451 || sheets[i].scrollHeight > p.height+1 ? [i+1] : []);
  return {pages, overflow, ms:Math.round(performance.now()-start)};
};