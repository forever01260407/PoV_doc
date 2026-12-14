const encoder=new TextEncoder();
export const random=()=>crypto.randomUUID();
export const hex=buffer=>Array.from(new Uint8Array(buffer),v=>v.toString(16).padStart(2,'0')).join('');
export async function digest(value) { return hex(await crypto.subtle.digest('SHA-256',encoder.encode(value))); }
export async function passwordHash(password,salt) {
 const key=await crypto.subtle.importKey('raw',encoder.encode(password),'PBKDF2',false,['deriveBits']);
 return hex(await crypto.subtle.deriveBits({name:'PBKDF2',salt:encoder.encode(salt),iterations:100000,hash:'SHA-256'},key,256));
}
export function cookie(req,name) { return req.headers.get('cookie')?.split(';').map(s=>s.trim()).find(s=>s.startsWith(name+'='))?.slice(name.length+1)||''; }
export function setCookie(req,name,value,maxAge) { return `${name}=${value}; Path=/; HttpOnly; SameSite=Lax; Max-Age=${maxAge}${new URL(req.url).protocol==='https:'?'; Secure':''}`; }
export const escape=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
export class HttpError extends Error { constructor(status,message){super(message);this.status=status;} }
export function requireThat(condition,message,status=400){if(!condition)throw new HttpError(status,message);}
export function field(form,name,max=500,required=false){const value=String(form.get(name)??'').trim();requireThat(value.length<=max,`${name} 長度超過限制。`);requireThat(!required||value.length>0,`請填寫 ${name}。`);return value;}
