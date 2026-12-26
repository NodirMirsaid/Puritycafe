// УСТАРЕЛО: снимки превью первой сборки из временного каталога (см. _build/README.md).
const {chromium}=require('playwright'); const fs=require('fs'); const path=require('path');
const P='/tmp/claude-0/s/824993430776/scratchpad/ds/project'; const R='/tmp/claude-0/s/824993430776/scratchpad/dsbuild/render';
const only=process.argv.slice(2); const theme=process.env.THEME||'base';
(async()=>{const b=await chromium.launch(); const errs=[];
 for (const name of fs.readdirSync(P+'/components')) {
  if (only.length && !only.includes(name)) continue;
  const f=P+'/components/'+name+'/preview.html'; if(!fs.existsSync(f)) continue;
  let html=fs.readFileSync(f,'utf8'); const m=/width=(\d+)/.exec(html.split('\n')[0]); const w=m?+m[1]:(name==='Cover'?960:760);
  html=html.replace('<head>',`<head><link rel="stylesheet" href="file://${P}/tokens.css"><link rel="stylesheet" href="file://${P}/components/bundle.css">`).replace('<html lang="ru">',`<html lang="ru" data-theme="${theme}">`);
  const tmp=R+'/'+name+'.html'; fs.writeFileSync(tmp,html);
  const p=await b.newPage({viewport:{width:w,height:300},deviceScaleFactor:1}); p.on('pageerror',e=>errs.push(name+': '+e.message)); p.on('console',m=>{if(m.type()==='error')errs.push(name+': '+m.text())});
  await p.goto('file://'+tmp); await p.evaluate(()=>document.fonts.ready);
  const sw=await p.evaluate(()=>document.documentElement.scrollWidth); if (sw>w+1) errs.push(`${name}: overflow ${sw}>${w}`);
  await p.screenshot({path:`${R}/${name}-${theme}.png`,fullPage:true}); await p.close(); }
 const fp=await b.newPage(); await fp.goto('file://'+R+'/Button.html').catch(()=>{}); 
 const fonts=await fp.evaluate(()=>[...document.fonts].filter(f=>f.status==='loaded').map(f=>f.family+' '+f.weight+' '+f.style)).catch(()=>[]);
 console.log('fonts loaded:',fonts.join(' | ')); console.log('errors:',errs.length?errs.join('\n'):'none'); await b.close();})();
