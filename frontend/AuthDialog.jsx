import React, { useEffect, useState } from 'react';
import { BookOpen, X } from 'lucide-react';
import { api } from './client.js';
export default function AuthDialog({mode,setMode,onClose,onSuccess}) {
  const [username,setUsername] = useState(''), [password,setPassword] = useState('');
  const [error,setError] = useState(''), [busy,setBusy] = useState(false);
  useEffect(() => { const close = e => {if(e.key === 'Escape' && !busy) onClose();}; document.addEventListener('keydown',close); return () => document.removeEventListener('keydown',close); }, [busy,onClose]);
  async function submit(e) { e.preventDefault();setBusy(true);setError('');try {onSuccess(await api(`/auth/${mode}`, {username,password}));} catch(e) {setError(e.message);} finally {setBusy(false);} }
  return <div className="modal-backdrop"><dialog open aria-modal="true" aria-labelledby="auth-title" onKeyDown={e => {
    if(e.key !== 'Tab') return;
    const nodes = [...e.currentTarget.querySelectorAll('button:not(:disabled),input:not(:disabled)')];
    if(e.shiftKey && document.activeElement === nodes[0]) {e.preventDefault();nodes.at(-1)?.focus();}
    if(!e.shiftKey && document.activeElement === nodes.at(-1)) {e.preventDefault();nodes[0]?.focus();}
  }}><button className="icon-button close" disabled={busy} onClick={onClose} aria-label="關閉登入"><X size={20}/></button><div className="brand-icon"><BookOpen size={24}/></div><h2 id="auth-title">{mode === 'login' ? '登入拾字' : '建立拾字帳號'}</h2><p>登入後即可讀取影片字幕、查看時間軸與搜尋內容。</p><form onSubmit={submit}><label>使用者名稱<input autoFocus value={username} onChange={e => setUsername(e.target.value)} required maxLength={60} autoComplete="username" placeholder="輸入使用者名稱"/></label><label>密碼<input type="password" value={password} onChange={e => setPassword(e.target.value)} required minLength={mode === 'register' ? 12 : 1} maxLength={128} autoComplete={mode === 'register' ? 'new-password' : 'current-password'} placeholder={mode === 'register' ? '至少 12 個字元' : '輸入你的密碼'}/></label>{error && <p className="error" role="alert">{error}</p>}<button className="primary full" disabled={busy}>{busy ? '處理中…' : mode === 'login' ? '登入' : '建立帳號'}</button></form><button className="text-button" disabled={busy} onClick={() => {setMode(mode === 'login' ? 'register' : 'login');setError('');}}>{mode === 'login' ? '還沒有帳號？建立帳號' : '已有帳號？登入'}</button></dialog></div>;
}


