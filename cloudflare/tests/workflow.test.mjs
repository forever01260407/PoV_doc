import {test,before,after} from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {Miniflare} from 'miniflare';
import {fileURLToPath} from 'node:url';
import {createDocument,applyAction,getDocument,all,first} from '../src/workflow.js';
let mf,db;
before(async()=>{
 mf=new Miniflare({modules:true,scriptPath:fileURLToPath(new URL('../dist/worker.js',import.meta.url)),compatibilityDate:'2026-05-01',compatibilityFlags:['nodejs_compat'],d1Databases:['DB']});
 db=await mf.getD1Database('DB');
 await db.exec((await readFile(new URL('../schema.sql',import.meta.url),'utf8')).replace(/\n/g,' '));
 await db.exec((await readFile(new URL('../seed.sql',import.meta.url),'utf8')).replace(/\n/g,' '));
});
after(async()=>{await mf?.dispose();});
const user=emp=>first(db,'SELECT u.*,t.Name UnitName FROM Users u JOIN Units t ON t.UnitCode=u.UnitCode WHERE EmpNo=?',emp);
async function create(){return createDocument(db,await user('101'),new URLSearchParams({Subject:'自動測試假公文',RequestId:crypto.randomUUID()}));}
async function act(id,emp,operation,extra={}){const d=await first(db,'SELECT * FROM Documents WHERE DocNo=?',id);return applyAction(db,await user(emp),new URLSearchParams({DocNo:id,RowVersion:d.RowVersion,operation,...extra}));}
test('nine fake accounts and seven units seeded',async()=>{assert.equal((await all(db,'SELECT EmpNo FROM Users')).length,9);assert.equal((await all(db,'SELECT UnitCode FROM Units')).length,7);});
test('each non-admin account can create, print and send from its own office',async()=>{
 for(const emp of ['101','201','202','301','401','402','601','701']){
  const actor=await user(emp),to=emp==='101'?'201':'101';
  const id=await createDocument(db,actor,new URLSearchParams({Subject:'各辦公室主動送件測試',RequestId:crypto.randomUUID()}));
  let d=await getDocument(db,actor,id);assert.equal(d.HolderEmpNo,emp);
  await act(id,emp,'PRINT');await act(id,emp,'SEND',{ToEmpNo:to});
  d=await getDocument(db,actor,id);assert.equal(d.HolderEmpNo,emp);assert.equal(d.Status,'PENDING');
  await act(id,to,'ACCEPT');await act(id,to,'CLOSE');
  const evt=await first(db,"SELECT * FROM DocumentEvents WHERE DocNo=? AND Action='CREATE'",id);
  assert.equal(evt.ByEmpNo,emp);assert.equal(evt.ByUnit,actor.UnitName);
 }
});
test('admin cannot initiate and unrelated staff cannot print another document',async()=>{
 await assert.rejects(()=>createDocument(db,{Role:'Admin'},new URLSearchParams()),/一般同仁/);
 const a=await user('201'),b=await user('202');
 const id=await createDocument(db,a,new URLSearchParams({Subject:'非相關人員不能列印',RequestId:crypto.randomUUID()}));
 const d=await getDocument(db,a,id);
 await assert.rejects(()=>applyAction(db,b,new URLSearchParams({DocNo:id,RowVersion:d.RowVersion,operation:'PRINT'})),/權限/);
});
test('send does not change holder; accept transfers; close preserves history',async()=>{
 const id=await create();await act(id,'101','SEND',{ToEmpNo:'201'});
 let d=await getDocument(db,await user('101'),id);assert.equal(d.HolderEmpNo,'101');assert.equal(d.Status,'PENDING');
 await act(id,'201','ACCEPT');d=await getDocument(db,await user('201'),id);assert.equal(d.HolderEmpNo,'201');
 await act(id,'201','CLOSE');d=await getDocument(db,await user('201'),id);assert.equal(d.Status,'CLOSED');assert.ok(d.ClosedAt);
 assert.deepEqual((await all(db,'SELECT Action FROM DocumentEvents WHERE DocNo=? ORDER BY Id',id)).map(e=>e.Action),['CREATE','SEND','ACCEPT','CLOSE']);
});
test('reject requires reason and retains sender',async()=>{const id=await create();await act(id,'101','SEND',{ToEmpNo:'201'});await assert.rejects(()=>act(id,'201','REJECT'),/原因/);await act(id,'201','REJECT',{Note:'送錯單位'});const d=await getDocument(db,await user('101'),id);assert.equal(d.HolderEmpNo,'101');assert.equal(d.Status,'HELD');});
test('recall removes visibility from unhandled recipient',async()=>{const id=await create(),b=await user('201');await act(id,'101','SEND',{ToEmpNo:'201'});await getDocument(db,b,id);await act(id,'101','RECALL');await assert.rejects(()=>getDocument(db,b,id),/權限/);});
test('unrelated users cannot read or accept',async()=>{const id=await create();await act(id,'101','SEND',{ToEmpNo:'201'});const u=await user('202');await assert.rejects(()=>getDocument(db,u,id),/權限/);await assert.rejects(()=>act(id,'202','ACCEPT'),/權限/);});
test('stale replay does not create extra handoffs or audit events',async()=>{const id=await create(),version=(await getDocument(db,await user('101'),id)).RowVersion;await act(id,'101','SEND',{ToEmpNo:'201'});await assert.rejects(()=>applyAction(db,{EmpNo:'101',Role:'Reception'},new URLSearchParams({DocNo:id,RowVersion:version,operation:'SEND',ToEmpNo:'202'})),/已變更/);assert.equal((await all(db,'SELECT Id FROM Handoffs WHERE DocNo=?',id)).length,1);assert.equal((await all(db,'SELECT Id FROM DocumentEvents WHERE DocNo=?',id)).length,2);});
test('concurrent acceptance versus recall has one winner and one audit event',async()=>{
 const id=await create();await act(id,'101','SEND',{ToEmpNo:'201'});const d=await getDocument(db,await user('101'),id),a=await user('101'),b=await user('201');
 const results=await Promise.allSettled([applyAction(db,b,new URLSearchParams({DocNo:id,RowVersion:d.RowVersion,operation:'ACCEPT'})),applyAction(db,a,new URLSearchParams({DocNo:id,RowVersion:d.RowVersion,operation:'RECALL'}))]);
 assert.equal(results.filter(r=>r.status==='fulfilled').length,1);assert.equal((await all(db,'SELECT Id FROM DocumentEvents WHERE DocNo=?',id)).length,3);assert.equal((await all(db,'SELECT Id FROM Handoffs WHERE DocNo=? AND Result IS NULL',id)).length,0);
});
test('admin override records reason and cancels pending handoff',async()=>{const id=await create();await act(id,'101','SEND',{ToEmpNo:'201'});await assert.rejects(()=>act(id,'000','ADMIN_FIX',{ToEmpNo:'202'}),/原因/);await act(id,'000','ADMIN_FIX',{ToEmpNo:'202',Note:'展示例外處理'});const d=await getDocument(db,await user('000'),id);assert.equal(d.HolderEmpNo,'202');assert.equal((await first(db,'SELECT Result FROM Handoffs WHERE DocNo=?',id)).Result,'RECALLED');});
test('reprints audited and closed docs reject send',async()=>{const id=await create();await act(id,'101','PRINT');await act(id,'101','PRINT');await act(id,'101','CLOSE');await assert.rejects(()=>act(id,'101','SEND',{ToEmpNo:'201'}));assert.deepEqual((await all(db,'SELECT Action FROM DocumentEvents WHERE DocNo=? ORDER BY Id',id)).map(e=>e.Action),['CREATE','PRINT','REPRINT','CLOSE']);});
test('HTTP enforces Origin and CSRF; direct three-digit login; role permissions',async()=>{
 const base='http://localhost',page=await mf.dispatchFetch(base+'/Account/Login'),markup=await page.text();
 const nonce=page.headers.get('set-cookie').split(';')[0],csrf=markup.match(/name="csrf" value="([^"]+)"/)[1];
 const body=new URLSearchParams({EmpNo:'201',Password:'201',csrf}).toString();
 const headers={'Content-Type':'application/x-www-form-urlencoded',Cookie:nonce};
 assert.equal((await mf.dispatchFetch(base+'/Account/Login',{method:'POST',headers,body})).status,403);
 const login=await mf.dispatchFetch(base+'/Account/Login',{method:'POST',headers:{...headers,Origin:base},body,redirect:'manual'});assert.equal(login.status,303);
 const session=login.headers.get('set-cookie').split(';')[0];
 assert.equal((await mf.dispatchFetch(base+'/',{headers:{Cookie:session}})).status,200);
 assert.equal((await mf.dispatchFetch(base+'/Admin',{headers:{Cookie:session}})).status,403);
 const createPage=await mf.dispatchFetch(base+'/Documents/Create',{headers:{Cookie:session}});assert.equal(createPage.status,200);
 const createHtml=await createPage.text();assert.match(createHtml,/第一承辦組/);
 const requestId=createHtml.match(/name="RequestId" value="([^"]+)"/)[1],csrfToken=createHtml.match(/name="csrf" value="([^"]+)"/)[1];
 const created=await mf.dispatchFetch(base+'/Documents/Create',{method:'POST',headers:{'Content-Type':'application/x-www-form-urlencoded',Origin:base,Cookie:session},body:new URLSearchParams({csrf:csrfToken,RequestId:requestId,Subject:'HTTP 一般同仁主動寄件'}).toString(),redirect:'manual'});
 assert.equal(created.status,303);
 const id=created.headers.get('location').split('/').pop();
 assert.equal((await mf.dispatchFetch(base+'/Documents/Qr/'+id,{headers:{Cookie:session}})).status,200);
 const failed=await mf.dispatchFetch(base+'/Account/Logout',{method:'POST',headers:{'Content-Type':'application/x-www-form-urlencoded',Origin:base,Cookie:session},body:'csrf=bad'});assert.equal(failed.status,403);
});
