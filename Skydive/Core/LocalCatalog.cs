using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Skydive;

// Win10+ inbox SQLite. Private names never enter the persistent database in
// clear text. Only the encrypted, versioned list of explicit bookmarks persists.
internal sealed class LocalCatalog:IDisposable
{
    const string Lib="winsqlite3.dll";
    const int Row=100,Done=101;
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)]string file,out nint db,int flags,nint vfs);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close_v2(nint db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_busy_timeout(nint db,int ms);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare_v2(nint db,[MarshalAs(UnmanagedType.LPUTF8Str)]string statement,int bytes,out nint query,nint tail);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(nint q);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(nint q);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_reset(nint q);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_text(nint q,int index,[MarshalAs(UnmanagedType.LPUTF8Str)]string value,int length,nint destructor);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_blob(nint q,int index,byte[] value,int length,nint destructor);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_int(nint q,int column);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_bytes(nint q,int column);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern nint sqlite3_column_blob(nint q,int column);
    nint db;
    internal const string Bookmarks="projects-v1.db";
    LocalCatalog(string file)
    {
        try{
            Check(sqlite3_open_v2(file,out db,0x10006,0));
            Check(sqlite3_busy_timeout(db,300));
            Execute("PRAGMA trusted_schema=OFF");
            Execute("PRAGMA temp_store=MEMORY");
        }
        catch{Dispose();throw;}
    }
    static void Check(int rc)
    {
        if(rc!=0)throw new IOException("Сбой локального каталога ("+rc+").");
    }
    nint Prepare(string sql)
    {
        Check(sqlite3_prepare_v2(db,sql,-1,out var q,0));return q;
    }
    void Execute(string sql)
    {
        nint q=Prepare(sql);
        try{
            int rc;
            while((rc=sqlite3_step(q))==Row){}
            if(rc!=Done)Check(rc);
        }finally{sqlite3_finalize(q);}
    }
    static LocalCatalog Persistent()
    {
        Directory.CreateDirectory(Paths.Home);
        string file=Paths.Data(Bookmarks);
        WorkspaceFiles.EnsurePlain(file);
        var connection=new LocalCatalog(file);
        try
        {
            connection.Execute("PRAGMA journal_mode=WAL");
            connection.Execute("PRAGMA secure_delete=ON");
            var q=connection.Prepare("PRAGMA user_version");
            int version;
            try{
                if(sqlite3_step(q)!=Row)throw new IOException();
                version=sqlite3_column_int(q,0);
            }finally{sqlite3_finalize(q);}
            if(version==0){
                connection.Execute("BEGIN IMMEDIATE");
                connection.Execute("CREATE TABLE IF NOT EXISTS bookmarks(id INTEGER PRIMARY KEY CHECK(id=1), protected_data BLOB NOT NULL)");
                connection.Execute("PRAGMA user_version=1");
                connection.Execute("COMMIT");
            }
            if(version>1)throw new IOException("Каталог создан более новой версией.");
            return connection;
        }
        catch{connection.Dispose();throw;}
    }
    internal static void SaveBookmarks<T>(T value,bool empty)
    {
        using var store=Persistent();
        if(empty)store.Execute("DELETE FROM bookmarks");
        else
        {
            byte[] plain=JsonSerializer.SerializeToUtf8Bytes(value);
            byte[] blob;
            try{blob=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);}
            finally{CryptographicOperations.ZeroMemory(plain);}
            var q=store.Prepare("INSERT OR REPLACE INTO bookmarks(id,protected_data) VALUES(1,?)");
            try
            {
                Check(sqlite3_bind_blob(q,1,blob,blob.Length,-1));
                int rc=sqlite3_step(q);if(rc!=Done)Check(rc);
            }
            finally{sqlite3_finalize(q);}
        }
        store.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
    }
    internal static T? LoadBookmarks<T>() where T:class
    {
        if(!File.Exists(Paths.Data(Bookmarks)))return null;
        using var store=Persistent();
        var q=store.Prepare("SELECT protected_data FROM bookmarks WHERE id=1");
        try{
            int rc=sqlite3_step(q);
            if(rc==Done)return null;
            if(rc!=Row)Check(rc);
            int size=sqlite3_column_bytes(q,0);
            if(size is <=0 or >512000)throw new IOException("Некорректный размер закладок.");
            var blob=new byte[size];Marshal.Copy(sqlite3_column_blob(q,0),blob,0,size);
            var plain=ProtectedData.Unprotect(blob,null,DataProtectionScope.CurrentUser);
            try{return JsonSerializer.Deserialize<T>(plain);}
            finally{CryptographicOperations.ZeroMemory(plain);}
        }finally{sqlite3_finalize(q);}
    }
    internal static LocalCatalog BuildNames(IReadOnlyList<ProjectEntry> items,CancellationToken cancel)
    {
        var connection=new LocalCatalog(":memory:");
        try{
            connection.Execute("CREATE VIRTUAL TABLE names USING fts5(name, tokenize='unicode61')");
            connection.Execute("BEGIN");
            var q=connection.Prepare("INSERT INTO names(name) VALUES(?)");
            try{
                foreach(var item in items)
                {
                    cancel.ThrowIfCancellationRequested();
                    Check(sqlite3_bind_text(q,1,ProjectQuery.Normalize(item.Name),-1,-1));
                    int rc=sqlite3_step(q);if(rc!=Done)Check(rc);
                    Check(sqlite3_reset(q));
                }
            }finally{sqlite3_finalize(q);}
            connection.Execute("COMMIT");
            return connection;
        }catch{connection.Dispose();throw;}
    }
    internal int[] Match(string[] tokens)
    {
        if(tokens.Length==0)return [];
        var q=Prepare("SELECT rowid FROM names WHERE names MATCH ? LIMIT 20000");
        try{
            string expr=string.Join(" AND ",tokens.Select(x=>"\""+x.Replace("\"","\"\"")+"\"*"));
            Check(sqlite3_bind_text(q,1,expr,-1,-1));
            List<int> results=[];
            int rc;
            while((rc=sqlite3_step(q))==Row)results.Add(sqlite3_column_int(q,0)-1);
            if(rc!=Done)Check(rc);
            return results.ToArray();
        }finally{sqlite3_finalize(q);}
    }
    public void Dispose()
    {
        var connection=Interlocked.Exchange(ref db,0);
        if(connection!=0)sqlite3_close_v2(connection);
    }
}
