using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AEON.Domain;
using AEON.Infrastructure;
using Microsoft.EntityFrameworkCore;

var connection=Environment.GetEnvironmentVariable("ConnectionStrings__Aeon") ?? throw new Exception("Set isolated modules connection");
if(new Npgsql.NpgsqlConnectionStringBuilder(connection).Database!="aeon_modules")throw new Exception("Only aeon_modules allowed");
await using var db=new AeonDb(new DbContextOptionsBuilder<AeonDb>().UseNpgsql(connection).UseSnakeCaseNamingConvention().Options);
var suffix=Guid.NewGuid().ToString("N")[..12];
var password=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
var user=new AppUser{Email=$"passkey-{suffix}@example.invalid",Nickname="pk"+suffix,PasswordHash=await new Passwords().HashAsync(password)};
user.Confirm(DateTimeOffset.UtcNow);db.Users.Add(user);await db.SaveChangesAsync();
using var http=new HttpClient{BaseAddress=new Uri("http://localhost:5183/api/v1/"),Timeout=TimeSpan.FromSeconds(10)};
http.DefaultRequestHeaders.Add("Origin","http://localhost:5183");
async Task<JsonElement> Post(string path,object body,HttpStatusCode expected=HttpStatusCode.OK){
 using var response=await http.PostAsJsonAsync(path,body);
 if(response.StatusCode!=expected)throw new Exception(path+": "+response.StatusCode+" "+await response.Content.ReadAsStringAsync());
 return response.StatusCode==HttpStatusCode.NoContent?default:JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
}
string B64(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
byte[] Join(params byte[][] arrays)=>arrays.SelectMany(x=>x).ToArray();
byte[] Text(string value)=>Encoding.UTF8.GetBytes(value);
var tokens=await Post("auth/login",new{email=user.Email,password});
http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",tokens.GetProperty("accessToken").GetString());
var registration=await Post("passkeys/register/options",new{password,label="Software authenticator check"});
using var signingKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
var point=signingKey.ExportParameters(false).Q;
var cose=Join(new byte[]{0xa5,0x01,0x02,0x03,0x26,0x20,0x01,0x21,0x58,0x20},point.X!,new byte[]{0x22,0x58,0x20},point.Y!);
var credentialId=RandomNumberGenerator.GetBytes(32);
var rpHash=SHA256.HashData(Text("localhost"));
var authData=Join(rpHash,new byte[]{0x45,0,0,0,0},new byte[16],new byte[]{0,32},credentialId,cose);
var attestation=Join(new byte[]{0xa3,0x63},Text("fmt"),new byte[]{0x64},Text("none"),new byte[]{0x67},Text("attStmt"),new byte[]{0xa0,0x68},Text("authData"),new byte[]{0x58,(byte)authData.Length},authData);
byte[] Client(string type,JsonElement options)=>JsonSerializer.SerializeToUtf8Bytes(new{type,challenge=options.GetProperty("challenge").GetString(),origin="http://localhost:5183",crossOrigin=false});
await Post("passkeys/register/finish",new{challengeId=registration.GetProperty("challengeId").GetGuid(),credential=new{id=B64(credentialId),rawId=B64(credentialId),type="public-key",clientExtensionResults=new{},response=new{clientDataJSON=B64(Client("webauthn.create",registration.GetProperty("options"))),attestationObject=B64(attestation),transports=new[]{"internal"}}}},HttpStatusCode.NoContent);
async Task<(Guid,object)> Assertion(uint counter,bool tamper=false){
 var options=await Post("passkeys/login/options",new{});
 var client=Client("webauthn.get",options.GetProperty("options"));
 var data=Join(rpHash,new byte[]{5,(byte)(counter>>24),(byte)(counter>>16),(byte)(counter>>8),(byte)counter});
 var signature=signingKey.SignData(Join(data,SHA256.HashData(client)),HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence);
 if(tamper)signature[^1]^=1;
 return (options.GetProperty("challengeId").GetGuid(),new{id=B64(credentialId),rawId=B64(credentialId),type="public-key",clientExtensionResults=new{},response=new{clientDataJSON=B64(client),authenticatorData=B64(data),signature=B64(signature),userHandle=B64(user.UserId.ToByteArray())}});
}
var assertion=await Assertion(1);
var loggedIn=await Post("passkeys/login/finish",new{challengeId=assertion.Item1,credential=assertion.Item2});
if(!loggedIn.TryGetProperty("accessToken",out _))throw new Exception("No session issued");
await Post("passkeys/login/finish",new{challengeId=assertion.Item1,credential=assertion.Item2},HttpStatusCode.BadRequest);
var bad=await Assertion(2,true);
await Post("passkeys/login/finish",new{challengeId=bad.Item1,credential=bad.Item2},HttpStatusCode.BadRequest);
var key=await db.Passkeys.AsNoTracking().SingleAsync(k=>k.UserId==user.UserId);
await Post("passkeys/"+key.Id+"/delete",new{password},HttpStatusCode.NoContent);
using var revoked=await http.GetAsync("passkeys");
if(revoked.StatusCode!=HttpStatusCode.Unauthorized)throw new Exception("Deleted key did not revoke session");
Console.WriteLine("PASS: WebAuthn registration, signed login, challenge replay rejection, tampered signature rejection, key deletion and session revocation.");
