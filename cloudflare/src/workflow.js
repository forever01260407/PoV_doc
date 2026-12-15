import {field,requireThat,random} from './security.js';
export const stmt=(db,sql,...args)=>db.prepare(sql).bind(...args);
export const all=async(db,sql,...args)=>(await stmt(db,sql,...args).all()).results;
export const first=(db,sql,...args)=>stmt(db,sql,...args).first();
export const actionNames={CREATE:'建檔',PRINT:'列印標籤',REPRINT:'補印標籤',SEND:'送件',ACCEPT:'簽收',REJECT:'拒收',RECALL:'撤回',CLOSE:'結案',ADMIN_FIX:'管理員更正持有人'};
export const roleNames={Admin:'管理員',Reception:'收發人員',Staff:'一般同仁'};
export const stateNames={HELD:'持有中',PENDING:'待簽收',CLOSED:'已結案'};
export function visible(user,alias='d'){
 if(user.Role!=='Staff')return {sql:'1=1',args:[]};
 return {sql:`(${alias}.HolderEmpNo=? OR EXISTS(SELECT 1 FROM DocumentEvents e WHERE e.DocNo=${alias}.DocNo AND e.ByEmpNo=?) OR EXISTS(SELECT 1 FROM Handoffs h WHERE h.DocNo=${alias}.DocNo AND (h.FromEmpNo=? OR (h.ToEmpNo=? AND (h.Result IS NULL OR h.Result IN ('ACCEPTED','REJECTED'))))))`,args:[user.EmpNo,user.EmpNo,user.EmpNo,user.EmpNo]};
}
export async function getDocument(db,user,id){const v=visible(user);const d=await first(db,`SELECT d.*,u.Name HolderName,t.Name HolderUnit FROM Documents d JOIN Users u ON u.EmpNo=d.HolderEmpNo JOIN Units t ON t.UnitCode=u.UnitCode WHERE d.DocNo=? AND ${v.sql}`,id,...v.args);requireThat(d,'找不到公文，或您沒有查閱權限。',404);return d;}
export async function createDocument(db,user,form){
 requireThat(['Reception','Staff'].includes(user.Role),'只有一般同仁或收發人員可以建立公文。',403);
 const input={subject:field(form,'Subject',300,true),recv:field(form,'RecvNo',80),agency:field(form,'SourceAgency',120),due:field(form,'DueDate',10),request:field(form,'RequestId',40,true)};
 requireThat(!input.due||/^\d{4}-\d{2}-\d{2}$/.test(input.due),'日期格式不正確。');
 const existing=await first(db,'SELECT DocNo FROM Documents WHERE RequestId=?',input.request);if(existing)return existing.DocNo;
 const now=Date.now(),year=new Date(now+8*3600000).getUTCFullYear(),version=random();
 const result=await db.batch([
 stmt(db,'INSERT INTO DocNoSequence(Year,LastNo) VALUES(?,1) ON CONFLICT(Year) DO UPDATE SET LastNo=LastNo+1',year),
 stmt(db,`INSERT INTO Documents(DocNo,RecvNo,Subject,SourceAgency,Status,HolderEmpNo,CreatedAt,DueDate,RowVersion,RequestId) SELECT 'DOC-'||Year||'-'||printf('%04d',LastNo),?,?,?,'HELD',?,?,?,?,? FROM DocNoSequence WHERE Year=? RETURNING DocNo`,input.recv,input.subject,input.agency,user.EmpNo,now,input.due,version,input.request,year),
 stmt(db,`INSERT INTO DocumentEvents(DocNo,Action,ByEmpNo,ByName,ByUnit,At,Note) SELECT DocNo,'CREATE',?,?,?,?,? FROM Documents WHERE RequestId=?`,user.EmpNo,user.Name,user.UnitName,now,'建立公文',input.request)
 ]);
 return result[1].results[0].DocNo;
}
export async function applyAction(db,user,form){
 const id=field(form,'DocNo',32,true),oldVersion=field(form,'RowVersion',40,true);
 const d=await getDocument(db,user,id),pending=await first(db,'SELECT * FROM Handoffs WHERE DocNo=? AND Result IS NULL',id);
 requireThat(d.RowVersion===oldVersion,'公文狀態已變更，請重新整理。',409);
 let action=field(form,'operation',20,true),note=field(form,'Note',500),holder=d.HolderEmpNo,status=d.Status,closed=d.ClosedAt;
 const now=Date.now(),version=random(),extra=[];
 const fenced='EXISTS(SELECT 1 FROM Documents WHERE DocNo=? AND RowVersion=?)';
 const isHolder=user.Role!=='Admin'&&holder===user.EmpNo;
 if(action==='SEND'){
  requireThat(isHolder&&status==='HELD'&&!pending,'只有目前持有人可以送出持有中的公文。',403);
  const to=await first(db,`SELECT u.*,t.Name UnitName FROM Users u JOIN Units t ON t.UnitCode=u.UnitCode WHERE u.EmpNo=? AND u.IsActive=1 AND u.Role!='Admin'`,field(form,'ToEmpNo',3,true));
  requireThat(to&&to.EmpNo!==user.EmpNo,'請選擇其他有效收件人。');
  extra.push(stmt(db,`INSERT INTO Handoffs(DocNo,FromEmpNo,ToEmpNo,FromName,ToName,FromUnit,ToUnit,SentAt,Note) SELECT ?,?,?,?,?,?,?,?,? WHERE ${fenced}`,id,user.EmpNo,to.EmpNo,user.Name,to.Name,user.UnitName,to.UnitName,now,note,id,version));
  note=`送給 ${to.EmpNo} ${to.Name}（${to.UnitName}）${note?'；'+note:''}`;status='PENDING';
 }else if(['ACCEPT','REJECT','RECALL'].includes(action)){
  requireThat(user.Role!=='Admin'&&status==='PENDING'&&pending,'目前沒有待簽收交接。',403);
  requireThat(action==='RECALL'?pending.FromEmpNo===user.EmpNo:pending.ToEmpNo===user.EmpNo,'您沒有這個交接動作的權限。',403);
  requireThat(action!=='REJECT'||note,'拒收時請填寫原因。');
  extra.push(stmt(db,`UPDATE Handoffs SET Result=?,ResolvedAt=?,Note=? WHERE Id=? AND Result IS NULL AND ${fenced}`,{ACCEPT:'ACCEPTED',REJECT:'REJECTED',RECALL:'RECALLED'}[action],now,note||pending.Note,pending.Id,id,version));
  status='HELD';if(action==='ACCEPT')holder=user.EmpNo;
 }else if(action==='CLOSE'){
  requireThat(isHolder&&status==='HELD'&&!pending,'只有持有人可以結案，待簽收時不能結案。',403);status='CLOSED';closed=now;
 }else if(action==='PRINT'||action==='REPRINT'){
  // getDocument above already restricts staff to documents they can view.
  const printed=await first(db,"SELECT Id FROM DocumentEvents WHERE DocNo=? AND Action IN ('PRINT','REPRINT') LIMIT 1",id);
  action=printed?'REPRINT':'PRINT';note=actionNames[action];
 }else if(action==='ADMIN_FIX'){
  requireThat(user.Role==='Admin'&&status!=='CLOSED','只有管理員可以更正未結案公文的持有人。',403);requireThat(note,'請填寫更正原因。');
  const to=await first(db,`SELECT u.*,t.Name UnitName FROM Users u JOIN Units t ON t.UnitCode=u.UnitCode WHERE u.EmpNo=? AND u.IsActive=1 AND u.Role!='Admin'`,field(form,'ToEmpNo',3,true));
  requireThat(to&&to.EmpNo!==holder,'請選擇不同的有效持有人。');
  if(pending)extra.push(stmt(db,`UPDATE Handoffs SET Result='RECALLED',ResolvedAt=?,Note=? WHERE Id=? AND ${fenced}`,now,'管理員更正持有人：'+note,pending.Id,id,version));
  note=`持有人由 ${holder} 更正為 ${to.EmpNo} ${to.Name}（${to.UnitName}）；原因：${note}`;holder=to.EmpNo;status='HELD';
 }else requireThat(false,'不支援的動作。');
 // All dependent writes are fenced by the winning version inside one D1 batch transaction.
 const result=await db.batch([
  stmt(db,'UPDATE Documents SET Status=?,HolderEmpNo=?,ClosedAt=?,RowVersion=? WHERE DocNo=? AND RowVersion=?',status,holder,closed??null,version,id,oldVersion),
  ...extra,
  stmt(db,`INSERT INTO DocumentEvents(DocNo,Action,ByEmpNo,ByName,ByUnit,At,Note) SELECT ?,?,?,?,?,?,? WHERE ${fenced}`,id,action,user.EmpNo,user.Name,user.UnitName,now,note,id,version)
 ]);
 requireThat(result[0].meta.changes===1,'公文狀態已變更，請重新整理。',409);
 return {id,action};
}
