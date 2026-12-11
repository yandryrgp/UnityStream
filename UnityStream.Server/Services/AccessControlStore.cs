using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace UnityStream.Server.Services;

public sealed class AccessControlStore
{
    private const int PasswordIterations = 600_000;
    private readonly string _connectionString;

    public AccessControlStore(IConfiguration configuration)
    {
        var configured = configuration["AccessControl:DatabasePath"];
        var path = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UnityStream", "unitystream-access.db")
            : Path.GetFullPath(configured);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate }.ToString();
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            PRAGMA foreign_keys=ON;
            CREATE TABLE IF NOT EXISTS Users(Id TEXT PRIMARY KEY,Username TEXT NOT NULL COLLATE NOCASE UNIQUE,DisplayName TEXT NOT NULL,PasswordHash TEXT NOT NULL,IsActive INTEGER NOT NULL DEFAULT 1,CreatedAtUtc TEXT NOT NULL,LastLoginAtUtc TEXT NULL);
            CREATE TABLE IF NOT EXISTS StreamingSessions(Id TEXT PRIMARY KEY,DeviceId TEXT NOT NULL UNIQUE,Name TEXT NOT NULL,OwnerUserId TEXT NOT NULL,CreatedAtUtc TEXT NOT NULL,IsActive INTEGER NOT NULL DEFAULT 1,FOREIGN KEY(OwnerUserId) REFERENCES Users(Id));
            CREATE TABLE IF NOT EXISTS SessionMemberships(Id TEXT PRIMARY KEY,SessionId TEXT NOT NULL,UserId TEXT NOT NULL,CanViewStream INTEGER NOT NULL,CanViewCommandCatalog INTEGER NOT NULL,PermissionsJson TEXT NOT NULL,GrantedBy TEXT NOT NULL,GrantedAtUtc TEXT NOT NULL,ExpiresAtUtc TEXT NULL,RevokedAtUtc TEXT NULL,Version INTEGER NOT NULL DEFAULT 1,UNIQUE(SessionId,UserId),FOREIGN KEY(SessionId) REFERENCES StreamingSessions(Id),FOREIGN KEY(UserId) REFERENCES Users(Id),FOREIGN KEY(GrantedBy) REFERENCES Users(Id));
            CREATE TABLE IF NOT EXISTS AuthTokens(TokenHash TEXT PRIMARY KEY,UserId TEXT NOT NULL,CreatedAtUtc TEXT NOT NULL,ExpiresAtUtc TEXT NOT NULL,RevokedAtUtc TEXT NULL,FOREIGN KEY(UserId) REFERENCES Users(Id));
            CREATE TABLE IF NOT EXISTS AuditLogs(Id INTEGER PRIMARY KEY AUTOINCREMENT,SessionId TEXT NULL,ActorUserId TEXT NULL,TargetUserId TEXT NULL,Action TEXT NOT NULL,DetailsJson TEXT NOT NULL,CreatedAtUtc TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_Memberships_Session ON SessionMemberships(SessionId);
            CREATE INDEX IF NOT EXISTS IX_Audit_Session_Date ON AuditLogs(SessionId,CreatedAtUtc);
            """;
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connectionString);
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
        cmd.ExecuteNonQuery();
        return db;
    }

    public bool HasUsers()
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT EXISTS(SELECT 1 FROM Users);";
        return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
    }

    public object Bootstrap(string username, string displayName, string password)
    {
        ValidateCredentials(username, displayName, password);
        using var db = Open(); using var tx = db.BeginTransaction();
        using var count = db.CreateCommand(); count.Transaction = tx; count.CommandText = "SELECT COUNT(*) FROM Users;";
        if (Convert.ToInt32(count.ExecuteScalar()) != 0) throw new InvalidOperationException("La cuenta inicial ya fue creada.");
        var id = Guid.NewGuid().ToString("N");
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO Users(Id,Username,DisplayName,PasswordHash,CreatedAtUtc) VALUES($id,$u,$d,$p,$t);";
        cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$u", username.Trim());
        cmd.Parameters.AddWithValue("$d", displayName.Trim()); cmd.Parameters.AddWithValue("$p", HashPassword(password));
        cmd.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToString("O")); cmd.ExecuteNonQuery();
        Audit(db, tx, null, id, id, "account.bootstrap", new { username }); tx.Commit();
        return new { userId=id, username=username.Trim(), displayName=displayName.Trim(), isActive=true };
    }

    public (string Token, object User) Login(string username, string password)
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Id,Username,DisplayName,PasswordHash,IsActive FROM Users WHERE Username=$u COLLATE NOCASE;";
        cmd.Parameters.AddWithValue("$u", username.Trim());
        using var reader = cmd.ExecuteReader();
        if (!reader.Read() || reader.GetInt32(4) != 1 || !VerifyPassword(password, reader.GetString(3)))
            throw new UnauthorizedAccessException("Usuario o contraseña incorrectos.");
        var id=reader.GetString(0); var user=reader.GetString(1); var display=reader.GetString(2); reader.Close();
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+','-').Replace('/','_');
        var expiry=DateTimeOffset.UtcNow.AddHours(12);
        using var update=db.CreateCommand(); update.CommandText="UPDATE Users SET LastLoginAtUtc=$t WHERE Id=$id;";
        update.Parameters.AddWithValue("$t",DateTimeOffset.UtcNow.ToString("O")); update.Parameters.AddWithValue("$id",id); update.ExecuteNonQuery();
        using var insert=db.CreateCommand(); insert.CommandText="INSERT INTO AuthTokens(TokenHash,UserId,CreatedAtUtc,ExpiresAtUtc) VALUES($h,$u,$c,$e);";
        insert.Parameters.AddWithValue("$h",TokenHash(token)); insert.Parameters.AddWithValue("$u",id);
        insert.Parameters.AddWithValue("$c",DateTimeOffset.UtcNow.ToString("O")); insert.Parameters.AddWithValue("$e",expiry.ToString("O")); insert.ExecuteNonQuery();
        return (token,new { userId=id,username=user,displayName=display,expiresAtUtc=expiry });
    }

    public bool TryAuthenticate(string token, out AuthenticatedUser user)
    {
        user=default!; if(string.IsNullOrWhiteSpace(token)) return false;
        using var db=Open(); using var cmd=db.CreateCommand();
        cmd.CommandText="""SELECT u.Id,u.Username,u.DisplayName FROM AuthTokens t JOIN Users u ON u.Id=t.UserId WHERE t.TokenHash=$h AND t.RevokedAtUtc IS NULL AND t.ExpiresAtUtc>$n AND u.IsActive=1;""";
        cmd.Parameters.AddWithValue("$h",TokenHash(token)); cmd.Parameters.AddWithValue("$n",DateTimeOffset.UtcNow.ToString("O"));
        using var r=cmd.ExecuteReader(); if(!r.Read()) return false;
        user=new AuthenticatedUser(r.GetString(0),r.GetString(1),r.GetString(2)); return true;
    }

    public void Logout(string token)
    {
        using var db=Open(); using var cmd=db.CreateCommand();
        cmd.CommandText="UPDATE AuthTokens SET RevokedAtUtc=$n WHERE TokenHash=$h AND RevokedAtUtc IS NULL;";
        cmd.Parameters.AddWithValue("$n",DateTimeOffset.UtcNow.ToString("O")); cmd.Parameters.AddWithValue("$h",TokenHash(token)); cmd.ExecuteNonQuery();
    }

    public object CreateSession(string owner, Guid deviceId, string name)
    {
        if(deviceId==Guid.Empty || string.IsNullOrWhiteSpace(name) || name.Length>100) throw new ArgumentException("Dispositivo o nombre de sesión inválido.");
        var id=Guid.NewGuid().ToString("N"); using var db=Open(); using var tx=db.BeginTransaction();
        using var cmd=db.CreateCommand(); cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO StreamingSessions(Id,DeviceId,Name,OwnerUserId,CreatedAtUtc) VALUES($i,$d,$n,$o,$t);";
        cmd.Parameters.AddWithValue("$i",id); cmd.Parameters.AddWithValue("$d",deviceId.ToString()); cmd.Parameters.AddWithValue("$n",name.Trim());
        cmd.Parameters.AddWithValue("$o",owner); cmd.Parameters.AddWithValue("$t",DateTimeOffset.UtcNow.ToString("O")); cmd.ExecuteNonQuery();
        Audit(db,tx,id,owner,owner,"session.created",new { deviceId,name }); tx.Commit();
        return new { sessionId=id,deviceId,name=name.Trim(),ownerUserId=owner };
    }

    public object? GetSessionByDevice(Guid deviceId)
    {
        using var db=Open(); using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT Id,DeviceId,Name,OwnerUserId FROM StreamingSessions WHERE DeviceId=$d AND IsActive=1;";
        cmd.Parameters.AddWithValue("$d",deviceId.ToString()); using var r=cmd.ExecuteReader();
        return r.Read() ? new { sessionId=r.GetString(0),deviceId=r.GetString(1),name=r.GetString(2),ownerUserId=r.GetString(3) } : null;
    }

    public object Grant(string owner,string session,string username,string display,string password,bool canViewStream,bool canViewCatalog,string[] permissions,DateTimeOffset? expiry)
    {
        if(string.IsNullOrWhiteSpace(username)||username.Length>80||string.IsNullOrWhiteSpace(display)||display.Length>120) throw new ArgumentException("Datos de usuario inválidos.");
        permissions ??=[];
        if(permissions.Length>100||permissions.Any(p=>string.IsNullOrWhiteSpace(p)||p.Length>100)||permissions.Distinct(StringComparer.Ordinal).Count()!=permissions.Length) throw new ArgumentException("Permisos inválidos o duplicados.");
        using var db=Open(); using var tx=db.BeginTransaction(); EnsureOwner(db,tx,session,owner);
        string? userId;
        using(var find=db.CreateCommand()){find.Transaction=tx;find.CommandText="SELECT Id FROM Users WHERE Username=$u COLLATE NOCASE;";find.Parameters.AddWithValue("$u",username.Trim());userId=find.ExecuteScalar() as string;}
        if(userId is null)
        {
            ValidateCredentials(username,display,password); userId=Guid.NewGuid().ToString("N");
            using var create=db.CreateCommand();create.Transaction=tx;create.CommandText="INSERT INTO Users(Id,Username,DisplayName,PasswordHash,CreatedAtUtc) VALUES($i,$u,$d,$p,$t);";
            create.Parameters.AddWithValue("$i",userId);create.Parameters.AddWithValue("$u",username.Trim());create.Parameters.AddWithValue("$d",display.Trim());
            create.Parameters.AddWithValue("$p",HashPassword(password));create.Parameters.AddWithValue("$t",DateTimeOffset.UtcNow.ToString("O"));create.ExecuteNonQuery();
        }
        if(userId==owner) throw new InvalidOperationException("El propietario no puede asignarse como operador.");
        using(var upsert=db.CreateCommand())
        {
            upsert.Transaction=tx;
            upsert.CommandText="""
                INSERT INTO SessionMemberships(Id,SessionId,UserId,CanViewStream,CanViewCommandCatalog,PermissionsJson,GrantedBy,GrantedAtUtc,ExpiresAtUtc,RevokedAtUtc,Version)
                VALUES($i,$s,$u,$v,$c,$p,$o,$t,$e,NULL,1)
                ON CONFLICT(SessionId,UserId) DO UPDATE SET CanViewStream=excluded.CanViewStream,CanViewCommandCatalog=excluded.CanViewCommandCatalog,PermissionsJson=excluded.PermissionsJson,GrantedBy=excluded.GrantedBy,GrantedAtUtc=excluded.GrantedAtUtc,ExpiresAtUtc=excluded.ExpiresAtUtc,RevokedAtUtc=NULL,Version=SessionMemberships.Version+1;
                """;
            upsert.Parameters.AddWithValue("$i",Guid.NewGuid().ToString("N"));upsert.Parameters.AddWithValue("$s",session);upsert.Parameters.AddWithValue("$u",userId);
            upsert.Parameters.AddWithValue("$v",canViewStream?1:0);upsert.Parameters.AddWithValue("$c",canViewCatalog?1:0);
            upsert.Parameters.AddWithValue("$p",JsonSerializer.Serialize(permissions));upsert.Parameters.AddWithValue("$o",owner);
            upsert.Parameters.AddWithValue("$t",DateTimeOffset.UtcNow.ToString("O"));upsert.Parameters.AddWithValue("$e",expiry?.ToString("O")??(object)DBNull.Value);upsert.ExecuteNonQuery();
        }
        Audit(db,tx,session,owner,userId,"membership.granted",new { canViewStream,canViewCatalog,permissions });tx.Commit();
        return GetMembership(session,userId)!;
    }

    public ViewerAuthorization? AuthorizeViewer(string userId, Guid deviceId)
    {
        using var db=Open(); using var cmd=db.CreateCommand();
        cmd.CommandText="""
            SELECT s.Id,s.OwnerUserId,m.CanViewStream,m.CanViewCommandCatalog,m.PermissionsJson,m.ExpiresAtUtc,m.RevokedAtUtc
            FROM StreamingSessions s LEFT JOIN SessionMemberships m ON m.SessionId=s.Id AND m.UserId=$user
            WHERE s.DeviceId=$device AND s.IsActive=1;
            """;
        cmd.Parameters.AddWithValue("$user",userId);cmd.Parameters.AddWithValue("$device",deviceId.ToString());
        using var r=cmd.ExecuteReader();if(!r.Read())return null;
        var sessionId=r.GetString(0);var ownerId=r.GetString(1);
        if(ownerId==userId)return new ViewerAuthorization(userId,sessionId,true,true,["*"]);
        if(r.IsDBNull(2)||r.GetInt32(2)!=1||!r.IsDBNull(6))return null;
        if(!r.IsDBNull(5)&&DateTimeOffset.TryParse(r.GetString(5),out var expiry)&&expiry<=DateTimeOffset.UtcNow)return null;
        var permissions=JsonSerializer.Deserialize<string[]>(r.GetString(4))??[];
        return new ViewerAuthorization(userId,sessionId,true,r.GetInt32(3)==1,permissions);
    }

    public Guid GetDeviceIdForSession(string sessionId)
    {
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT DeviceId FROM StreamingSessions WHERE Id=$s AND IsActive=1;";
        cmd.Parameters.AddWithValue("$s",sessionId);var value=cmd.ExecuteScalar() as string;
        return Guid.TryParse(value,out var id)?id:Guid.Empty;
    }
    public string? GetUserIdByUsername(string username)
    {
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT Id FROM Users WHERE Username=$u COLLATE NOCASE;";
        cmd.Parameters.AddWithValue("$u",username.Trim());return cmd.ExecuteScalar() as string;
    }

    public object[] Members(string owner,string session)
    {
        using var db=Open();EnsureOwner(db,null,session,owner);using var cmd=db.CreateCommand();
        cmd.CommandText="""SELECT u.Id,u.Username,u.DisplayName,m.CanViewStream,m.CanViewCommandCatalog,m.PermissionsJson,m.GrantedAtUtc,m.ExpiresAtUtc,m.RevokedAtUtc,m.Version FROM SessionMemberships m JOIN Users u ON u.Id=m.UserId WHERE m.SessionId=$s ORDER BY u.Username;""";
        cmd.Parameters.AddWithValue("$s",session);using var r=cmd.ExecuteReader();var rows=new List<object>();
        while(r.Read()) rows.Add(new { userId=r.GetString(0),username=r.GetString(1),displayName=r.GetString(2),canViewStream=r.GetInt32(3)==1,
            canViewCommandCatalog=r.GetInt32(4)==1,permissions=JsonSerializer.Deserialize<string[]>(r.GetString(5))??[],grantedAtUtc=r.GetString(6),
            expiresAtUtc=r.IsDBNull(7)?null:r.GetString(7),revokedAtUtc=r.IsDBNull(8)?null:r.GetString(8),version=r.GetInt32(9) });
        return rows.ToArray();
    }

    public object? GetMembership(string session,string user)
    {
        using var db=Open();using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT u.Id,u.Username,u.DisplayName,m.CanViewStream,m.CanViewCommandCatalog,m.PermissionsJson,m.Version,m.ExpiresAtUtc,m.RevokedAtUtc FROM SessionMemberships m JOIN Users u ON u.Id=m.UserId WHERE m.SessionId=$s AND m.UserId=$u;";
        cmd.Parameters.AddWithValue("$s",session);cmd.Parameters.AddWithValue("$u",user);using var r=cmd.ExecuteReader();if(!r.Read())return null;
        return new { userId=r.GetString(0),username=r.GetString(1),displayName=r.GetString(2),canViewStream=r.GetInt32(3)==1,
            canViewCommandCatalog=r.GetInt32(4)==1,permissions=JsonSerializer.Deserialize<string[]>(r.GetString(5))??[],version=r.GetInt32(6),
            expiresAtUtc=r.IsDBNull(7)?null:r.GetString(7),revokedAtUtc=r.IsDBNull(8)?null:r.GetString(8) };
    }

    public void Revoke(string owner,string session,string user)
    {
        using var db=Open();using var tx=db.BeginTransaction();EnsureOwner(db,tx,session,owner);using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="UPDATE SessionMemberships SET RevokedAtUtc=$t,Version=Version+1 WHERE SessionId=$s AND UserId=$u AND RevokedAtUtc IS NULL;";
        cmd.Parameters.AddWithValue("$t",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$s",session);cmd.Parameters.AddWithValue("$u",user);
        if(cmd.ExecuteNonQuery()>0)Audit(db,tx,session,owner,user,"membership.revoked",new { });tx.Commit();
    }

    public object[] AuditEntries(string owner,string session,int limit)
    {
        using var db=Open();EnsureOwner(db,null,session,owner);using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT Id,ActorUserId,TargetUserId,Action,DetailsJson,CreatedAtUtc FROM AuditLogs WHERE SessionId=$s ORDER BY Id DESC LIMIT $l;";
        cmd.Parameters.AddWithValue("$s",session);cmd.Parameters.AddWithValue("$l",Math.Clamp(limit,1,500));using var r=cmd.ExecuteReader();var rows=new List<object>();
        while(r.Read())rows.Add(new { id=r.GetInt64(0),actorUserId=r.IsDBNull(1)?null:r.GetString(1),targetUserId=r.IsDBNull(2)?null:r.GetString(2),action=r.GetString(3),details=r.GetString(4),createdAtUtc=r.GetString(5) });
        return rows.ToArray();
    }

    private static void EnsureOwner(SqliteConnection db,SqliteTransaction? tx,string session,string owner)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="SELECT EXISTS(SELECT 1 FROM StreamingSessions WHERE Id=$s AND OwnerUserId=$o AND IsActive=1);";
        cmd.Parameters.AddWithValue("$s",session);cmd.Parameters.AddWithValue("$o",owner);
        if(Convert.ToInt32(cmd.ExecuteScalar())!=1)throw new UnauthorizedAccessException("Solo el propietario puede administrar esta sesión.");
    }

    private static void Audit(SqliteConnection db,SqliteTransaction? tx,string? session,string? actor,string? target,string action,object details)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO AuditLogs(SessionId,ActorUserId,TargetUserId,Action,DetailsJson,CreatedAtUtc) VALUES($s,$a,$t,$x,$d,$n);";
        cmd.Parameters.AddWithValue("$s",session??(object)DBNull.Value);cmd.Parameters.AddWithValue("$a",actor??(object)DBNull.Value);
        cmd.Parameters.AddWithValue("$t",target??(object)DBNull.Value);cmd.Parameters.AddWithValue("$x",action);cmd.Parameters.AddWithValue("$d",JsonSerializer.Serialize(details));
        cmd.Parameters.AddWithValue("$n",DateTimeOffset.UtcNow.ToString("O"));cmd.ExecuteNonQuery();
    }

    private static void ValidateCredentials(string username,string display,string password)
    {
        if(string.IsNullOrWhiteSpace(username)||username.Length>80||string.IsNullOrWhiteSpace(display)||display.Length>120||string.IsNullOrEmpty(password)||password.Length<12||password.Length>256)
            throw new ArgumentException("Usuario/nombre inválido o contraseña fuera del rango permitido (12–256 caracteres).");
    }
    private static string HashPassword(string password)
    {
        var salt=RandomNumberGenerator.GetBytes(16);
        var hash=Rfc2898DeriveBytes.Pbkdf2(password,salt,PasswordIterations,HashAlgorithmName.SHA256,32);
        return "pbkdf2-sha256$"+PasswordIterations+"$"+Convert.ToBase64String(salt)+"$"+Convert.ToBase64String(hash);
    }
    private static bool VerifyPassword(string password,string stored)
    {
        var p=stored.Split('$');if(p.Length!=4||p[0]!="pbkdf2-sha256"||!int.TryParse(p[1],out var iterations)||iterations<100000||iterations>1000000)return false;
        try{var salt=Convert.FromBase64String(p[2]);var expected=Convert.FromBase64String(p[3]);var actual=Rfc2898DeriveBytes.Pbkdf2(password,salt,iterations,HashAlgorithmName.SHA256,expected.Length);return CryptographicOperations.FixedTimeEquals(actual,expected);}catch(FormatException){return false;}
    }
    private static string TokenHash(string token)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public sealed record AuthenticatedUser(string Id,string Username,string DisplayName);
}

public sealed record ViewerAuthorization(string UserId,string SessionId,bool CanViewStream,bool CanViewCommandCatalog,string[] Permissions)
{
    public bool CanControl => Permissions.Contains("*",StringComparer.Ordinal) || Permissions.Length > 0;
}
