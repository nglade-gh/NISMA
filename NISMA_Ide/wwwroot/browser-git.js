// Dépôt local dans le seul dossier choisi. Aucun transport HTTP.
(function () {
  'use strict';
  function disk(root) {
    const fail = code => Object.assign(new Error(code),{code});
    const wrap = fn => async (...args) => {
      try { return await fn(...args); }
      catch (e) {
        if (e.name === 'NotFoundError') throw fail('ENOENT');
        if (e.name === 'TypeMismatchError') throw fail('ENOTDIR');
        throw e;
      }
    };
    async function at(path, create = false) {
      const parts = path.split('/').filter(p => p && p !== '.');
      if (parts.some(p => p === '..' || /[\\:\0]/.test(p))) throw fail('EPERM');
      const name = parts.pop();
      let dir = root;
      for (const part of parts) dir = await dir.getDirectoryHandle(part, {create});
      return {dir, name};
    }
    async function directory(path, create) {
      const {dir,name} = await at(path,create);
      return name ? dir.getDirectoryHandle(name,{create}) : dir;
    }
    const stat = wrap(async path => {
      const {dir,name} = await at(path);
      let file;
      if (name) {
        try { file = await (await dir.getFileHandle(name)).getFile(); }
        catch (e) { if (e.name !== 'TypeMismatchError') throw e; await dir.getDirectoryHandle(name); }
      }
      const ms = file ? file.lastModified : 0;
      return {isFile:()=>!!file,isDirectory:()=>!file,isSymbolicLink:()=>false,
        mode:file ? 0o100644 : 0o40755, size:file ? file.size : 0, mtimeMs:ms,ctimeMs:ms,
        mtime:new Date(ms),ctime:new Date(ms),dev:0,ino:0,uid:0,gid:0};
    });
    const remove = wrap(async path => {
      const {dir,name} = await at(path);
      await dir.removeEntry(name);
    });
    return {promises:{
      stat, lstat:stat, unlink:remove, rmdir:remove,
      mkdir:wrap(async path => { await directory(path,true); }),
      readdir:wrap(async path => {
        const names=[];
        for await (const name of (await directory(path)).keys()) names.push(name);
        return names.sort();
      }),
      readFile:wrap(async (path,options) => {
        const {dir,name}=await at(path);
        const file=await (await dir.getFileHandle(name)).getFile();
        return options?.encoding || typeof options === 'string' ? file.text() : new Uint8Array(await file.arrayBuffer());
      }),
      writeFile:wrap(async (path,data) => {
        const {dir,name}=await at(path,true);
        const stream=await (await dir.getFileHandle(name,{create:true})).createWritable();
        try { await stream.write(data); await stream.close(); }
        catch (e) { await stream.abort().catch(()=>{}); throw e; }
      }),
      readlink: async ()=>{throw fail('EINVAL');}, symlink:async ()=>{throw fail('EPERM');}
    }};
  }
  window.paulGit = function (handle) {
    const fs = disk(handle), repo = {fs,dir:'/'};
    return async function (request) {
      const {op,value,files}=request;
      if (op==='init') await git.init({...repo,defaultBranch:'main'});
      try { await fs.promises.stat('/.git/HEAD'); }
      catch(e) { if (e.code==='ENOENT') return {initialized:false}; throw e; }
      const branches=await git.listBranches(repo);
      const branch=await git.currentBranch(repo);
      const matrix=await git.statusMatrix(repo);
      const changes=matrix.filter(([,a,b,c])=>a!==b||b!==c);
      if (op==='branch'||op==='switch') {
        if (!value || !branches.includes(branch)) throw Error('Créez un premier commit et indiquez une branche.');
        if (op==='branch') await git.branch({...repo,ref:value});
        else {
          if (changes.length || !branches.includes(value)) throw Error('Validez les changements avant de changer de branche.');
          await git.checkout({...repo,ref:value});
        }
      } else if (op==='commit') {
        const author={name:request.author,email:request.email};
        if (!author.name || !author.email || !value || !files.length) throw Error('Renseignez le nom, le courriel, le message et cochez des fichiers.');
        if (matrix.some(([path,a,,c])=>a!==c&&!files.includes(path))) throw Error('Index déjà préparé en dehors de la sélection.');
        for (const filepath of files) {
          const row = changes.find(r=>r[0]===filepath);
          if (!row) throw Error('Actualisez la liste des fichiers.');
          await (row[2] ? git.add : git.remove)({...repo,filepath});
        }
        await git.commit({...repo,message:value,author});
      } else {
        const log=branches.includes(branch) ? await git.log({...repo,depth:20}) : [];
        return {initialized:true,branch,branches,changes:changes.map(([file,a,b])=>({file,status:!a?'A':!b?'D':'M'})),
          log:log.map(row=>row.oid.slice(0,8)+' '+row.commit.message.split('\n')[0]).join('\n')};
      }
      return window.paulGit(handle)({op:'status'});
    };
  };
})();
