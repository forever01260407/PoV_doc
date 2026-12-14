import QRCode from 'qrcode';
import {cookie,setCookie,digest,passwordHash,random,requireThat,field,HttpError,escape} from './security.js';
import {stmt,all,first,visible,getDocument,createDocument,applyAction,actionNames} from './workflow.js';
import * as view from './views.js';

const redirect=(location,headers={})=>new Response(null,{status:303,headers:{Location:location,...headers}});
const html=(title,body,user=null,status=200,scripts='')=>new Response(view.layout(title,body,user,scripts),{status,headers:{'Content-Type':'text/html; charset=utf-8'}});
const flash=(message)=>`<div class="notice success" role="status">${escape(message)}</div>`;
async function actor(req,db){
 const token=cookie(req,'PaperTrailSession');if(!token)return null;
 return first(db,`SELECT u.*,t.Name UnitName,s.Csrf FROM Sessions s JOIN Users u ON u.EmpNo=s.EmpNo JOIN Units t ON t.UnitCode=u.UnitCode WHERE s.TokenHash=? AND s.ExpiresAt>? AND s.Stamp=u.Stamp AND u.IsActive=1`,await digest(token),Date.now());
}
async function formData(req){
 requireThat(Number(req.headers.get('content-length')||0)<=16000,'輸入資料過長。',413);
 requireThat((req.headers.get('content-type')||'').startsWith('application/x-www-form-urlencoded'),'不支援的表單格式。',415);
 const text=await req.text();requireThat(text.length<=16000,'輸入資料過長。',413);return new URLSearchParams(text);
}
async function dashboard(req,db,user,url){
 let tab=url.searchParams.get('tab')|| (user.Role==='Admin'?'all':'mine'),q=(url.searchParams.get('q')||'').trim().slice(0,300);
 const v=visible(user);let filter=v.sql,args=[...v.args];
 if(q){
  const exact=await first(db,`SELECT d.DocNo FROM Documents d WHERE d.DocNo=? AND ${v.sql}`,q,...v.args);if(exact)return redirect('/Documents/Details/'+exact.DocNo);
  filter+=` AND (d.DocNo LIKE ? ESCAPE '\\' OR d.Subject LIKE ? ESCAPE '\\' OR d.RecvNo LIKE ? ESCAPE '\\')`;
  const pattern='%'+q.replace(/[\\%_]/g,c=>'\\'+c)+'%';args.push(pattern,pattern,pattern);
 }else if(tab==='inbox'){filter+=' AND h.ToEmpNo=?';args.push(user.EmpNo);}
 else if(tab==='outbox'){filter+=' AND h.FromEmpNo=?';args.push(user.EmpNo);}
 else if(tab!=='all'){filter+=" AND d.HolderEmpNo=? AND d.Status!='CLOSED'";args.push(user.EmpNo);}
 const result=await db.batch([
  stmt(db,`SELECT d.*,u.Name HolderName,t.Name HolderUnit,h.ToEmpNo,h.ToName FROM Documents d JOIN Users u ON u.EmpNo=d.HolderEmpNo JOIN Units t ON t.UnitCode=u.UnitCode LEFT JOIN Handoffs h ON h.DocNo=d.DocNo AND h.Result IS NULL WHERE ${filter} ORDER BY d.CreatedAt DESC LIMIT 100`,...args),
  stmt(db,`SELECT (SELECT COUNT(*) FROM Documents WHERE HolderEmpNo=? AND Status='HELD') held,(SELECT COUNT(*) FROM Handoffs WHERE ToEmpNo=? AND Result IS NULL) inbox,(SELECT COUNT(*) FROM Handoffs WHERE FromEmpNo=? AND Result IS NULL) outbox`,user.EmpNo,user.EmpNo,user.EmpNo)
 ]);
 return html('公文工作台',view.dashboard(user,result[0].results,result[1].results[0],tab,q),user);
}
async function adminPost(db,user,path,form){
 requireThat(user.Role==='Admin','只有管理員可以使用此功能。',403);
 if(path==='/Admin/SaveUnit'){
  const code=field(form,'UnitCode',12,true),name=field(form,'Name',60,true),room=field(form,'Room',20);
  requireThat(/^[A-Z0-9]{2,12}$/.test(code),'單位代碼須為 2–12 碼大寫英文或數字。');
  await stmt(db,'INSERT INTO Units(UnitCode,Name,Room) VALUES(?,?,?) ON CONFLICT(UnitCode) DO UPDATE SET Name=excluded.Name,Room=excluded.Room',code,name,room).run();return redirect('/Admin?done=unit');
 }
 const emp=field(form,'EmpNo',3,true);requireThat(/^\d{3}$/.test(emp),'員工編號須為三碼數字。');
 if(path==='/Admin/ResetPassword'){
  const salt=random(),hash=await passwordHash(emp,salt);
  const result=await db.batch([stmt(db,'UPDATE Users SET PasswordHash=?,Salt=?,Stamp=?,FailedCount=0,LockedUntil=NULL WHERE EmpNo=?',hash,salt,random(),emp),stmt(db,'DELETE FROM Sessions WHERE EmpNo=?',emp)]);
  requireThat(result[0].meta.changes===1,'找不到帳號。',404);return redirect('/Admin?done=reset');
 }
 requireThat(path==='/Admin/UserEdit','找不到頁面。',404);
 const name=field(form,'Name',60,true),unit=field(form,'UnitCode',12,true),role=field(form,'Role',12,true),active=form.get('IsActive')==='true'?1:0,isNew=form.get('isNew')==='true';
 requireThat(['Staff','Reception','Admin'].includes(role),'角色不正確。');requireThat(+emp<500||+emp>599,'500–599 為保留區段。');
 requireThat(await first(db,'SELECT UnitCode FROM Units WHERE UnitCode=?',unit),'請選擇有效單位。');
 const existing=await first(db,'SELECT * FROM Users WHERE EmpNo=?',emp);
 requireThat(isNew?!existing:!!existing,isNew?'員工編號已存在。':'找不到帳號。');
 if(role==='Admin'){
  const held=await first(db,"SELECT DocNo FROM Documents WHERE HolderEmpNo=? AND Status!='CLOSED' LIMIT 1",emp);
  const pending=await first(db,'SELECT Id FROM Handoffs WHERE ToEmpNo=? AND Result IS NULL LIMIT 1',emp);
  requireThat(!held&&!pending,'此帳號仍有公文待處理，請先完成交接。');
 }
 if(isNew){const salt=random();await stmt(db,'INSERT INTO Users(EmpNo,Name,UnitCode,Role,IsActive,PasswordHash,Salt,Stamp) VALUES(?,?,?,?,?,?,?,?)',emp,name,unit,role,active,await passwordHash(emp,salt),salt,random()).run();}
 else{
  const result=await stmt(db,`UPDATE Users SET Name=?,UnitCode=?,Role=?,IsActive=?,Stamp=? WHERE EmpNo=? AND (Role!='Admin' OR (?=1 AND ?='Admin') OR (SELECT COUNT(*) FROM Users WHERE IsActive=1 AND Role='Admin')>1)`,name,unit,role,active,random(),emp,active,role).run();
  requireThat(result.meta.changes===1,'必須保留至少一位有效管理員。');
 }
 return redirect('/Admin?done=user');
}
async function route(req,env){
 const url=new URL(req.url),path=url.pathname.replace(/\/$/,'')||'/',db=env.DB;
 if(path==='/health')return Response.json({ok:true,edition:'cloudflare-demo'});
 if(!['GET','POST'].includes(req.method))throw new HttpError(405,'不支援的請求方法。');
 const user=await actor(req,db);
 if(path==='/Account/Login'){
  if(user)return redirect('/');
  const nonce=cookie(req,'PaperTrailLogin')||random();
  if(req.method==='GET'){
   const response=html('登入',view.login(nonce));response.headers.set('Set-Cookie',setCookie(req,'PaperTrailLogin',nonce,3600));return response;
  }
  requireThat(req.headers.get('origin')===url.origin,'表單來源不正確，請重新開啟登入頁。',403);
  const form=await formData(req);requireThat(cookie(req,'PaperTrailLogin')&&form.get('csrf')===nonce,'表單已失效，請重新登入。',403);
  const emp=field(form,'EmpNo',3,true),pass=String(form.get('Password')||'');
  requireThat(/^\d{3}$/.test(emp)&&pass.length>0&&pass.length<=64,'請填寫三碼員工編號及密碼。');
  const u=await first(db,'SELECT * FROM Users WHERE EmpNo=?',emp),now=Date.now();
  const valid=u&&u.IsActive&&!(u.LockedUntil>now)&&await passwordHash(pass,u.Salt)===u.PasswordHash;
  if(!valid){
   if(u&&u.IsActive&&!(u.LockedUntil>now))await stmt(db,'UPDATE Users SET LockedUntil=CASE WHEN FailedCount>=4 THEN ? ELSE NULL END,FailedCount=CASE WHEN FailedCount>=4 THEN 0 ELSE FailedCount+1 END WHERE EmpNo=?',now+900000,emp).run();
   return html('登入',view.login(nonce,'帳號或密碼不正確，或帳號暫時無法登入。連續輸錯 5 次鎖定 15 分鐘。'),null,400);
  }
  const token=random()+random(),tokenHash=await digest(token);
  await db.batch([stmt(db,'DELETE FROM Sessions WHERE ExpiresAt<=?',now),stmt(db,'UPDATE Users SET FailedCount=0,LockedUntil=NULL WHERE EmpNo=?',emp),stmt(db,'INSERT INTO Sessions(TokenHash,EmpNo,Csrf,ExpiresAt,Stamp) VALUES(?,?,?,?,?)',tokenHash,emp,random(),now+8*3600000,u.Stamp)]);
  return redirect('/',{'Set-Cookie':setCookie(req,'PaperTrailSession',token,8*3600)});
 }
 if(!user)return redirect('/Account/Login');
 if(req.method==='POST'){
  requireThat(req.headers.get('origin')===url.origin,'表單來源不正確，請重新整理。',403);
  const form=await formData(req);requireThat(form.get('csrf')===user.Csrf,'表單已失效，請重新整理。',403);
  if(path==='/Account/Logout'){await stmt(db,'DELETE FROM Sessions WHERE TokenHash=?',await digest(cookie(req,'PaperTrailSession'))).run();return redirect('/Account/Login',{'Set-Cookie':setCookie(req,'PaperTrailSession','',0)});}
  if(path==='/Documents/Create')return redirect('/Documents/Details/'+await createDocument(db,user,form));
  if(path==='/Documents/Act'){
   const result=await applyAction(db,user,form);
   return redirect(`/Documents/${['PRINT','REPRINT'].includes(result.action)?'Label':'Details'}/${result.id}?done=${result.action}`);
  }
  if(path==='/Account/ChangePassword'){
   const current=String(form.get('CurrentPassword')||''),next=String(form.get('NewPassword')||''),confirm=String(form.get('ConfirmPassword')||'');
   requireThat(current.length<=64&&next.length>0&&next.length<=64&&next===confirm,'新密碼與確認密碼不相同，或長度超過 64 個字元。');
   requireThat(await passwordHash(current,user.Salt)===user.PasswordHash,'目前密碼不正確。');
   const salt=random();await db.batch([stmt(db,'UPDATE Users SET PasswordHash=?,Salt=?,Stamp=? WHERE EmpNo=?',await passwordHash(next,salt),salt,random(),user.EmpNo),stmt(db,'DELETE FROM Sessions WHERE EmpNo=?',user.EmpNo)]);
   return redirect('/Account/Login',{'Set-Cookie':setCookie(req,'PaperTrailSession','',0)});
  }
  if(path.startsWith('/Admin/'))return adminPost(db,user,path,form);
  throw new HttpError(404,'找不到頁面。');
 }
 if(path==='/'||path==='/Home/Index')return dashboard(req,db,user,url);
 if(path==='/Documents/Create'){requireThat(user.Role==='Reception','只有收發人員可以建檔。',403);return html('建立公文',view.create(user),user);}
 if(path==='/Home/Scan')return html('掃碼查詢',view.scan(),user,200,view.scanScripts);
 if(path==='/Account/ChangePassword')return html('修改密碼',view.password(user),user);
 const match=path.match(/^\/Documents\/(Details|Label|Qr)\/(DOC-\d{4}-\d{4,9})$/);
 if(match){
  const [,type,id]=match,d=await getDocument(db,user,id);
  if(type==='Qr'||type==='Label'){
   requireThat(['Admin','Reception'].includes(user.Role),'您沒有列印權限。',403);
   if(type==='Qr')return new Response(await QRCode.toString(id,{type:'svg',errorCorrectionLevel:'Q',margin:4,width:256}),{headers:{'Content-Type':'image/svg+xml; charset=utf-8'}});
   return html('列印標籤',view.label(d),user);
  }
  const data=await db.batch([stmt(db,'SELECT * FROM Handoffs WHERE DocNo=? ORDER BY Id',id),stmt(db,'SELECT * FROM DocumentEvents WHERE DocNo=? ORDER BY Id',id),stmt(db,"SELECT u.EmpNo,u.Name,t.Name UnitName FROM Users u JOIN Units t ON t.UnitCode=u.UnitCode WHERE u.IsActive=1 AND u.Role!='Admin' AND u.EmpNo!=? ORDER BY u.EmpNo",d.HolderEmpNo)]);
  const done=url.searchParams.get('done');return html(id,(actionNames[done]?flash(actionNames[done]+'完成。'):'')+view.detail(user,d,...data.map(r=>r.results)),user);
 }
 if(path==='/Admin'||path==='/Admin/UserEdit'){
  requireThat(user.Role==='Admin','只有管理員可以使用此功能。',403);
  const units=await all(db,'SELECT * FROM Units ORDER BY UnitCode');
  if(path==='/Admin/UserEdit'){
   const id=url.searchParams.get('id'),edit=id?await first(db,'SELECT EmpNo,Name,UnitCode,Role,IsActive FROM Users WHERE EmpNo=?',id):null;
   requireThat(!id||edit,'找不到帳號。',404);return html(edit?'編輯帳號':'建立帳號',view.userEdit(user,edit,units),user);
  }
  const users=await all(db,'SELECT u.EmpNo,u.Name,u.Role,u.IsActive,t.Name UnitName FROM Users u JOIN Units t ON t.UnitCode=u.UnitCode ORDER BY u.EmpNo');
  const messages={unit:'單位已儲存。',user:'帳號已儲存，新增帳號的預設密碼與員工編號相同。',reset:'密碼已重設為員工編號，可直接登入。'};
  return html('帳號與單位',(messages[url.searchParams.get('done')]?flash(messages[url.searchParams.get('done')]):'')+view.admin(user,users,units),user);
 }
 throw new HttpError(404,'找不到頁面。');
}
export default {async fetch(req,env){
 let response;
 try{response=await route(req,env);}catch(error){
  const status=error instanceof HttpError?error.status:500;
  if(status===500)console.error('Request failed',error.message);
  response=html(status===409?'公文狀態已變更':'暫時無法完成操作',`<section class="panel"><h1>${status===409?'公文狀態已變更':'暫時無法完成操作'}</h1><p role="alert">${escape(status===500?'資料正在更新或服務暫時忙碌，請稍後重新整理。':error.message)}</p><p>可回上一頁重新整理後再試。</p><a class="button" href="/">回公文工作台</a></section>`,null,status);
 }
 const result=new Response(response.body,response);
 for(const [key,value] of Object.entries({'Cache-Control':'no-store','X-Content-Type-Options':'nosniff','Referrer-Policy':'same-origin','X-Frame-Options':'DENY','Permissions-Policy':'camera=(self), microphone=(), geolocation=()','Content-Security-Policy':"default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; connect-src 'self'; worker-src 'self' blob:; object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'"}))result.headers.set(key,value);
 return result;
}};
