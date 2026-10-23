import React, { useEffect, useRef, useState } from 'react';
import { Bookmark, Folder, FolderOpen, Layers, Pencil, Plus, Search, Trash2, X } from 'lucide-react';
import { api } from './client.js';

export default function SubtitleLibrary({items,setItems,categories,setCategories,busy,onOpen,onWorking}) {
  const [query,setQuery]=useState(''), [selected,setSelected]=useState('all');
  const [working,setWorking]=useState(false), [error,setError]=useState(''), [notice,setNotice]=useState('');
  const [editor,setEditor]=useState(null), [name,setName]=useState('');
  const locked=busy || working;
  const active=categories.find(c=>c.id===selected);
  const heading=selected==='all' ? '全部收藏' : active?.name || '全部收藏';
  const inCategory=items.filter(item=>selected==='all' || item.categoryId===selected);
  const visible=inCategory.filter(item=>item.title.toLocaleLowerCase().includes(query.trim().toLocaleLowerCase()));
  const count=id=>items.filter(item=>id==='all' || item.categoryId===id).length;
  const categoryName=id=>categories.find(c=>c.id===id)?.name || '';
  function choose(id) {setSelected(id);setQuery('');setError('');setNotice('');}
  function edit(mode,category=null) {setEditor({mode,category});setName(category?.name || '');setError('');}
  async function operation(action) {
    setWorking(true);onWorking(true);setError('');setNotice('');
    try {await action();} catch(e) {setError(e.message);} finally {setWorking(false);onWorking(false);}
  }
  async function assign(item,categoryId) {
    await operation(async()=>{
      await api(`/subtitles/${item.id}/category`,{categoryId:categoryId || null},'PUT');
      setItems(previous=>previous.map(row=>row.id===item.id ? {...row,categoryId:categoryId || null} : row));
      setNotice(categoryId ? `「${item.title}」已移至「${categoryName(categoryId)}」。` : '已取消分類，字幕仍保留在「全部收藏」。');
    });
  }
  async function submit(e) {
    e.preventDefault();
    await operation(async()=>{
      if(editor.mode==='delete') {
        await api(`/categories/${editor.category.id}`,undefined,'DELETE');
        setCategories(previous=>previous.filter(c=>c.id!==editor.category.id));
        setItems(previous=>previous.map(row=>row.categoryId===editor.category.id ? {...row,categoryId:null} : row));
        choose('all');setNotice('分類已刪除，原有字幕仍保留在「全部收藏」。');
      } else {
        const category=await api(editor.mode==='create' ? '/categories' : `/categories/${editor.category.id}`,{name:name.trim()},editor.mode==='create' ? 'POST' : 'PUT');
        setCategories(previous=>[...previous.filter(c=>c.id!==category.id),category].sort((a,b)=>a.name.localeCompare(b.name,'zh-Hant')));
        setEditor(null);

        choose(category.id);setNotice(editor.mode==='create' ? `已新增「${category.name}」分類。` : '分類名稱已更新。');
      }
      setEditor(null);
    });
  }
  return <section aria-label="我的收藏">
    <div className="page-heading"><div><span className="eyebrow">你的字幕資料庫</span><h1>我的收藏</h1><p>用分類整理影片，讓值得回看的內容更好找。</p></div><span className="collection-total">{items.length} 份字幕</span></div>
    <div className="collection-layout">
      <aside className="collection-sidebar" aria-label="收藏分類"><div className="folder-heading"><span>分類</span></div><nav aria-label="分類清單">{[['all','全部收藏',Layers],...categories.map(c=>[c.id,c.name,Folder])].map(([id,label,Icon])=><button key={id} className="folder-button" disabled={locked} aria-current={selected===id ? 'page' : undefined} onClick={()=>choose(id)}><Icon size={17}/><span>{label}</span><small>{count(id)}</small></button>)}</nav><button className="new-folder" disabled={locked} onClick={()=>edit('create')}><Plus size={16}/>新增分類</button></aside>
      <div className="collection-content"><div className="collection-heading"><div><h2><FolderOpen size={21}/>{heading}</h2><p>{inCategory.length} 份字幕</p></div>{active && <div className="folder-actions"><button className="icon-button" disabled={locked} onClick={()=>edit('rename',active)} aria-label={`重新命名「${active.name}」`}><Pencil size={17}/></button><button className="icon-button" disabled={locked} onClick={()=>edit('delete',active)} aria-label={`刪除分類「${active.name}」`}><Trash2 size={17}/></button></div>}</div>
      <label className="search-box collection-search"><Search size={18}/><input aria-label="搜尋收藏標題" placeholder={`搜尋${heading}的影片標題…`} value={query} onChange={e=>setQuery(e.target.value)}/>{query && <button className="icon-button" onClick={()=>setQuery('')} aria-label="清除收藏搜尋"><X size={16}/></button>}</label>
      {error && !editor && <p className="error" role="alert">{error}</p>}{notice && <p className="notice" role="status">{notice}</p>}
      {busy ? <p role="status">正在讀取收藏…</p> : <><div className="collection-grid">{visible.map(item=><article className="note-card" key={item.id}><div className="collection-card-top"><Bookmark size={19}/>{item.categoryId && <span>{categoryName(item.categoryId)}</span>}</div><button className="note-title" disabled={locked} onClick={()=>onOpen(item.id)}>{item.title}</button><div className="note-meta"><span>{item.sourceLanguage}</span><time>{new Date(item.createdAt).toLocaleDateString('zh-TW')} 收藏</time></div><label className="card-category">分類<select aria-label={`「${item.title}」的分類`} disabled={locked} value={item.categoryId || ''} onChange={e=>assign(item,e.target.value)}><option value="">不指定分類</option>{categories.map(c=><option key={c.id} value={c.id}>{c.name}</option>)}</select></label></article>)}</div>{!visible.length && <div className="empty"><FolderOpen size={30}/><h3>{query ? '找不到符合的影片' : '這裡還沒有字幕'}</h3><p>{query ? '換個關鍵字，或清除搜尋試試看。' : selected==='all' ? '讀取影片後，按「儲存字幕」就能收藏。' : '到「全部收藏」選擇影片，再用卡片下方選單移入這個分類。'}</p>{query ? <button className="outline" onClick={()=>setQuery('')}>清除搜尋</button> : selected!=='all' && <button className="outline" onClick={()=>choose('all')}>查看全部收藏</button>}</div>}</>}
      </div>
    </div>
    {editor && <CategoryDialog editor={editor} name={name} setName={setName} working={working} error={error} onClose={()=>{setEditor(null);setError('');}} onSubmit={submit}/>}
  </section>;
}
function CategoryDialog({editor,name,setName,working,error,onClose,onSubmit}) {
  const ref=useRef(null), trigger=useRef(document.activeElement);
  useEffect(()=>{ref.current.showModal();return ()=>trigger.current?.focus();},[]);
  const removing=editor.mode==='delete';
  return <dialog className="category-dialog" ref={ref} aria-labelledby="category-dialog-title" onCancel={e=>{e.preventDefault();if(!working)onClose();}}><form onSubmit={onSubmit}><h2 id="category-dialog-title">{removing ? '刪除分類？' : editor.mode==='rename' ? '重新命名分類' : '新增分類'}</h2><p>{removing ? `「${editor.category.name}」中的字幕仍會保留在「全部收藏」，不會刪除字幕。` : '依主題、用途或學習計畫整理，例如：投資、程式學習。'}</p>{!removing && <label>分類名稱<input autoFocus required maxLength={40} value={name} disabled={working} onChange={e=>setName(e.target.value)} placeholder="例如：程式學習"/></label>}{error && <p className="error" role="alert">{error}</p>}<div className="dialog-actions"><button type="button" className="outline" disabled={working} onClick={onClose}>取消</button><button className={removing ? 'danger' : 'primary'} disabled={working || (!removing && !name.trim())}>{working ? '處理中…' : removing ? '刪除分類' : editor.mode==='rename' ? '儲存名稱' : '建立分類'}</button></div></form></dialog>;
}



