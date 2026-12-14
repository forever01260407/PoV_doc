import {writeFile} from 'node:fs/promises';
import {passwordHash,random} from '../src/security.js';
const quote=s=>"'"+s.replaceAll("'","''")+"'";
const units=[['ADM','系統管理',''],['RCV','收發室','501'],['SEC1','第一承辦組','502'],['DIV','課長室','503'],['SEC2','第二承辦組','504'],['DIR','主任室','505'],['HEAD','處長室','506']];
const people=[['000','管理員','ADM','Admin'],['101','A','RCV','Reception'],['201','B','SEC1','Staff'],['202','C','SEC1','Staff'],['301','D（課長）','DIV','Staff'],['401','E','SEC2','Staff'],['402','F','SEC2','Staff'],['601','G（主任）','DIR','Staff'],['701','H（處長）','HEAD','Staff']];
const statements=units.map(u=>`INSERT OR IGNORE INTO Units (UnitCode,Name,Room) VALUES (${u.map(quote).join(',')});`);
for(const [emp,name,unit,role] of people){const salt=random();statements.push(`INSERT OR IGNORE INTO Users (EmpNo,Name,UnitCode,Role,PasswordHash,Salt,Stamp) VALUES (${[emp,name,unit,role,await passwordHash(emp,salt),salt,random()].map(quote).join(',')});`);}
const now=Date.now(),year=new Date(now+8*3600000).getUTCFullYear();
statements.push(`INSERT INTO DocNoSequence(Year,LastNo) VALUES(${year},2) ON CONFLICT(Year) DO UPDATE SET LastNo=MAX(LastNo,2);`);
for(const [no,subject,state,request] of [[1,'展示範例｜年度預算資料送審','HELD','demo-held-v1'],[2,'展示範例｜經費核銷資料確認','PENDING','demo-pending-v1']]){
 const id=`DOC-${year}-${String(no).padStart(4,'0')}`;
 statements.push(`INSERT OR IGNORE INTO Documents(DocNo,RecvNo,Subject,SourceAgency,Status,HolderEmpNo,CreatedAt,RowVersion,RequestId) VALUES(${[id,'DEMO-'+no,subject,'假資料機關',state,'101'].map(quote).join(',')},${now-3600000},${quote(random())},${quote(request)});`);
 statements.push(`INSERT INTO DocumentEvents(DocNo,Action,ByEmpNo,ByName,ByUnit,At,Note) SELECT DocNo,'CREATE','101','A','收發室',${now-3600000},'建立展示用假公文' FROM Documents WHERE RequestId=${quote(request)} AND NOT EXISTS(SELECT 1 FROM DocumentEvents e WHERE e.DocNo=Documents.DocNo);`);
 if(state==='PENDING'){
  statements.push(`INSERT INTO Handoffs(DocNo,FromEmpNo,ToEmpNo,FromName,ToName,FromUnit,ToUnit,SentAt,Note) SELECT DocNo,'101','201','A','B','收發室','第一承辦組',${now-1800000},'展示用：請協助確認資料' FROM Documents WHERE RequestId=${quote(request)} AND NOT EXISTS(SELECT 1 FROM Handoffs h WHERE h.DocNo=Documents.DocNo);`);
  statements.push(`INSERT INTO DocumentEvents(DocNo,Action,ByEmpNo,ByName,ByUnit,At,Note) SELECT DocNo,'SEND','101','A','收發室',${now-1800000},'送給 201 B（第一承辦組）' FROM Documents WHERE RequestId=${quote(request)} AND NOT EXISTS(SELECT 1 FROM DocumentEvents e WHERE e.DocNo=Documents.DocNo AND e.Action='SEND');`);
 }
}
await writeFile(new URL('../seed.sql',import.meta.url),statements.join('\n')+'\n');
console.log('Generated seed for 9 fake accounts and 2 sample documents; existing records are not overwritten.');
