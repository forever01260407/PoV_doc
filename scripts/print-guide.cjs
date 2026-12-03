const {chromium}=require('playwright');
const path=require('node:path');
const {pathToFileURL}=require('node:url');
const fs=require('node:fs/promises');
(async()=>{
    const root=path.resolve(__dirname,'..');
    const output=path.join(root,'output/pdf');
    await fs.mkdir(output,{recursive:true});
    const browser=await chromium.launch({executablePath:'C:/Program Files/Google/Chrome/Application/chrome.exe',headless:true});
    try {
        const page=await browser.newPage();
        await page.goto(pathToFileURL(path.join(root,'docs/操作說明.html')).href);
        await page.pdf({path:path.join(output,'操作說明.pdf'),preferCSSPageSize:true,printBackground:true});
        console.log('操作說明已匯出至 output/pdf。');
    } finally {await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
