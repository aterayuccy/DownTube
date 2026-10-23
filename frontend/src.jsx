import React, { useEffect, useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { ArrowRight, ArrowUpRight, Bookmark, BookOpen, Check, Clock, Copy, FileText, Link, LoaderCircle, LogOut, Search, X } from 'lucide-react';
import AuthDialog from './AuthDialog.jsx';
import SubtitleLibrary from './SubtitleLibrary.jsx';
import { api } from './client.js';
import './style.css';

const time = seconds => { const n = Math.max(0, Math.floor(seconds)); return n >= 3600 ? `${Math.floor(n/3600)}:${String(Math.floor(n/60)%60).padStart(2,'0')}:${String(n%60).padStart(2,'0')}` : `${Math.floor(n/60)}:${String(n%60).padStart(2,'0')}`; };
function App() {
  const [user,setUser] = useState(null), [authLoading,setAuthLoading] = useState(true), [auth,setAuth] = useState(null);
  const [url,setUrl] = useState(''), [video,setVideo] = useState(null), [source,setSource] = useState('');
  const [captions,setCaptions] = useState(null), [query,setQuery] = useState(''), [busy,setBusy] = useState(false), [error,setError] = useState('');
  const [categories,setCategories]=useState([]);
  const [page,setPage]=useState('reader'), [items,setItems]=useState([]), [draftId,setDraftId]=useState(null), [saved,setSaved]=useState(false), [saving,setSaving]=useState(false);
  const [copyStatus,setCopyStatus]=useState(''), [copying,setCopying]=useState(false);
  const urlInput=useRef(null);
  const pending = useRef(false), controller = useRef(null);
  useEffect(()=>{setCopyStatus('');},[captions]);
  useEffect(() => { api('/auth/me').then(setUser).catch(() => {}).finally(() => setAuthLoading(false)); return () => controller.current?.abort(); }, []);
  async function read(knownUser = user, selectedSource) {
    if (!knownUser) { pending.current = true; setAuth('login'); return; }
    const request = new AbortController(); controller.current = request;
    setBusy(true); setError(''); setCaptions(null); setQuery(''); setDraftId(null); setSaved(false);
    try {
      const info = selectedSource ? video : await api('/videos/inspect', {url}, 'POST', request.signal);
      setVideo(info);
      if (!info.tracks.length) throw new Error('這支影片沒有可讀取的字幕，請換一支有字幕的影片。');
      const code = selectedSource || info.tracks[0].code; setSource(code);
      const data = await api('/videos/captions', {url,sourceLanguage:code}, 'POST', request.signal);
      setCaptions(data.captions); setDraftId(data.draftId);
    } catch(e) { if(e.name !== 'AbortError') {setError(e.message); if(e.status === 401) {setUser(null); pending.current=true; setAuth('login');}} }
    finally {setBusy(false); controller.current=null;}
  }
  async function logout() {
    try { await api('/auth/logout', {}); setUser(null); setVideo(null); setCaptions(null); setQuery(''); setError(''); setItems([]); setCategories([]); setSaved(false); setDraftId(null); setPage('reader'); }
    catch(e) {setError(e.message);}
  }
  async function library(knownUser=user) {
    if(!knownUser) {pending.current='library';setAuth('login');return;}
    setPage('library');setBusy(true);setError('');
    try {const [savedItems,folders]=await Promise.all([api('/subtitles'),api('/categories')]);setItems(savedItems);setCategories(folders);} catch(e) {setError(e.message);} finally {setBusy(false);}
  }
  async function save() {
    setSaving(true);setError('');
    try {await api('/subtitles',{draftId});setSaved(true);} catch(e) {setError(e.message);} finally {setSaving(false);}
  }
  async function openSubtitle(id) {
    setBusy(true);setError('');
    try {
      const data=await api(`/subtitles/${id}`);
      setVideo({id:data.videoId,title:data.title,tracks:[]});setUrl(`https://www.youtube.com/watch?v=${data.videoId}`);
      setSource(data.sourceLanguage);setCaptions(data.captions);setDraftId(null);setSaved(true);setQuery('');setPage('reader');
    } catch(e) {setError(e.message);} finally {setBusy(false);}
  }
  function changeUrl(value) {
    setUrl(value);setVideo(null);setCaptions(null);setQuery('');setError('');setDraftId(null);setSaved(false);
  }
  async function copyCaptions() {
    if(!captions?.length) return;
    setCopying(true);setCopyStatus('');
    try {
      await navigator.clipboard.writeText(captions.map(c=>c.text).join('\n'));
      setCopyStatus(`已複製全部 ${captions.length} 段字幕，可直接貼到其他地方。`);
    } catch {
      setCopyStatus('無法存取剪貼簿，請允許瀏覽器的剪貼簿權限後再試。');
    } finally {setCopying(false);}
  }
  const needle=query.trim().toLocaleLowerCase();
  const filtered=(captions || []).map((c,index)=>({...c,index})).filter(c=>c.text.toLocaleLowerCase().includes(needle));
  function highlight(text) {
    if(!needle) return text;
    const parts=[]; let from=0; let index;
    while((index=text.toLocaleLowerCase().indexOf(needle,from)) !== -1) { parts.push(text.slice(from,index),<mark key={index}>{text.slice(index,index+needle.length)}</mark>); from=index+needle.length; }
    parts.push(text.slice(from)); return parts;
  }
  return <>
    <header className="topbar"><button className="brand" disabled={busy || saving} onClick={()=>setPage('reader')} aria-label="拾字首頁"><span className="brand-icon"><BookOpen size={23}/></span><strong>拾字<small>CAPTION NOTES</small></strong></button><div className="account">{user ? <><button className="profile" disabled={busy || saving} onClick={()=>library()} aria-label="開啟我的收藏" title="我的收藏" aria-current={page==='library' ? 'page' : undefined}><span className="avatar">{Array.from(user.name)[0]}</span><span className="profile-name">{user.name}</span></button><button className="icon-button" disabled={busy || saving} onClick={logout} aria-label="登出"><LogOut size={18}/></button></> : <button className="outline" disabled={authLoading} onClick={()=>setAuth('login')}>登入 / 註冊</button>}</div></header>
    <main className="workspace subtitle-workspace">
      {page === 'reader' && <div className="page-heading"><div><span className="eyebrow">YOUTUBE 字幕閱讀工具</span><h1>讀字幕，找到你想看的那一刻。</h1><p>貼上影片網址，閱讀原始字幕、搜尋關鍵字，再從時間軸回到影片。</p></div></div>}
      {error && <div className="error" role="alert"><span>{error}</span><button className="icon-button" onClick={()=>setError('')} aria-label="關閉錯誤"><X size={18}/></button></div>}
      {page === 'library' ? <SubtitleLibrary items={items} setItems={setItems} categories={categories} setCategories={setCategories} busy={busy} onOpen={openSubtitle} onWorking={setSaving}/> : <><section className="source-card" aria-label="影片來源"><h2>讀取字幕</h2><form onSubmit={e=>{e.preventDefault();read();}}><label htmlFor="url">YouTube 影片網址</label><div className="url-row"><div className="url-field"><Link size={18}/><input ref={urlInput} id="url" type="url" required value={url} disabled={busy || saving} placeholder="https://www.youtube.com/watch?v=…" onChange={e=>changeUrl(e.target.value)}/>{url && <button type="button" className="icon-button clear-url" disabled={busy || saving} aria-label="清除網址" onClick={()=>{changeUrl('');urlInput.current?.focus();}}><X size={17}/></button>}</div><button className="primary" disabled={busy || saving || authLoading || !url.trim()}>{busy ? <LoaderCircle className="spin" size={17}/> : <ArrowRight size={17}/>} {busy ? '讀取中…' : '讀取字幕'}</button></div></form>
      {!user && <p className="hint">登入後即可讀取；登入時會保留你貼上的網址。</p>}
      {video?.tracks.length > 0 && <div className="source-select"><label htmlFor="source">影片提供的字幕語言</label><select id="source" value={source} disabled={busy || saving} onChange={e=>read(user,e.target.value)}>{[...new Map(video.tracks.map(t=>[t.code,t])).values()].map(t=><option key={t.code} value={t.code}>{t.name}{t.autoGenerated ? '（自動字幕）' : ''}</option>)}</select></div>}
      {busy && <div className="loading-line" role="status"><span>正在讀取 YouTube 字幕…</span><button className="outline" onClick={()=>controller.current?.abort()}>取消</button></div>}</section>
      {captions && <section className="reader" aria-label="字幕與時間軸"><div className="reader-heading"><div><span className="eyebrow">字幕原文</span><h2>{video.title}</h2><div className="reader-meta"><span>{captions.length} 段字幕</span><a href={`https://www.youtube.com/watch?v=${video.id}`} target="_blank" rel="noreferrer">開啟影片<ArrowUpRight size={14}/></a><span>{source}</span></div></div><div className="reader-actions"><button className="outline" disabled={copying || !captions.length} onClick={copyCaptions}><Copy size={17}/>{copying ? '複製中…' : '複製全部字幕'}</button><button className={saved ? 'outline' : 'primary'} disabled={saved || saving || busy || !draftId} onClick={save}>{saved ? <Check size={17}/> : <Bookmark size={17}/>} {saved ? '已儲存' : saving ? '儲存中…' : '儲存字幕'}</button></div></div><div className="reader-content">{copyStatus && <p className="notice" role="status">{copyStatus}</p>}{saved && <p className="hint" role="status">已儲存至「我的收藏」。</p>}{!saved && <p className="hint">尚未儲存 · 可在讀取後一小時內儲存。</p>}<div className="caption-tools"><span className="hint">點擊時間，在 YouTube 開啟對應片段。</span><label className="search-box"><Search size={17}/><input aria-label="搜尋字幕" placeholder="搜尋字幕關鍵字…" value={query} onChange={e=>setQuery(e.target.value)}/>{query && <button className="icon-button" onClick={()=>setQuery('')} aria-label="清除搜尋"><X size={16}/></button>}</label></div><p className="hint" role="status">{needle ? `找到 ${filtered.length} 段符合的字幕` : `共 ${captions.length} 段字幕，依時間排列`}</p><div className="caption-scroll" tabIndex={0} aria-label="字幕閱讀區">{filtered.map(c=><div className="caption" key={c.index}>{Number.isFinite(c.start) ? <a className="caption-time" href={`https://www.youtube.com/watch?v=${video.id}&t=${Math.max(0,Math.floor(c.start))}s`} target="_blank" rel="noreferrer" aria-label={`跳到影片 ${time(c.start)}`}>{time(c.start)}</a> : <span className="caption-time">—</span>}<p>{highlight(c.text)}</p></div>)}{!filtered.length && <div className="empty compact"><p>{needle ? '沒有符合的字幕，試試其他關鍵字。' : '沒有可顯示的字幕。'}</p>{needle && <button className="outline" onClick={()=>setQuery('')}>清除搜尋</button>}</div>}</div></div></section>}
      {!captions && !busy && <div className="how-it-works">{[[FileText,'讀取字幕','閱讀影片提供的原始字幕'],[Clock,'時間軸','點擊時間，回到對應片段'],[Search,'搜尋字幕','用關鍵字快速定位內容']].map(([Icon,title,description])=><div key={title}><Icon size={20}/><h2>{title}</h2><p>{description}</p></div>)}</div>}
      </>}<footer><BookOpen size={15}/><span>拾字 · 專注字幕，快速找到影片內容。</span></footer>
    </main>
    {auth && <AuthDialog mode={auth} setMode={setAuth} onClose={()=>{setAuth(null);pending.current=false;}} onSuccess={u=>{setUser(u);setAuth(null);const next=pending.current;pending.current=false;if(next === 'library') library(u);else if(next) read(u);}}/>}
  </>;
}
createRoot(document.getElementById('root')).render(<App/>);



