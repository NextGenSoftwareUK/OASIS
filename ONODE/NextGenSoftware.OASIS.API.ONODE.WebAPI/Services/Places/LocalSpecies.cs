using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;

// Return public taxon names only. Never send observation coordinates or observer identities to the game.
public sealed record LocalSpecies(long Key, string Name, string Group)
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect=false })
        { Timeout=TimeSpan.FromSeconds(8), MaxResponseContentBufferSize=4194304 };

    internal static string Search(double latitude,double longitude)
    {
        double lat=Math.Round(latitude,1), lon=Math.Round(longitude,1);
        return FormattableString.Invariant($"https://api.gbif.org/v1/occurrence/search?decimalLatitude={Math.Max(-90,lat-.05):F2},{Math.Min(90,lat+.05):F2}&decimalLongitude={Math.Max(-180,lon-.05):F2},{Math.Min(180,lon+.05):F2}&occurrenceStatus=PRESENT&license=CC0_1_0&hasGeospatialIssue=false&limit=150");
    }

    public static async Task<LocalSpecies[]> Load(double latitude,double longitude,CancellationToken token)
    {
        try
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,Search(latitude,longitude));
            request.Headers.UserAgent.ParseAdd("OurWorldNatureJournal/1.0 (+https://ourworldthegame.com)");
            using var response=await Client.SendAsync(request,token);
            if(!response.IsSuccessStatusCode) return null;
            using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            return Parse(doc.RootElement);
        }
        catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
    }

    public static LocalSpecies[] Parse(JsonElement root)
    {
        if(root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("results",out var rows) ||
           rows.ValueKind!=JsonValueKind.Array) return null;
        var species=new Dictionary<long,LocalSpecies>();
        foreach(var row in rows.EnumerateArray())
        {
            string Field(string field)=>row.TryGetProperty(field,out var val) && val.ValueKind==JsonValueKind.String ? val.GetString() : "";
            if(row.ValueKind!=JsonValueKind.Object || !row.TryGetProperty("speciesKey",out var key) ||
               key.ValueKind!=JsonValueKind.Number || !key.TryGetInt64(out var id) || id<=0 ||
               Field("occurrenceStatus") is not ("PRESENT" or "DETECTED") || !Field("license").Contains("creativecommons.org/publicdomain/zero/1.0/")) continue;
            string name=Field("species");
            if(name.Length is <2 or >80 || name.Any(c=>char.IsControl(c)||c=='<'||c=='>')) continue;
            string group=Field("kingdom") switch {
                "Plantae"=>"Plant", "Fungi"=>"Fungus",
                "Animalia"=>Field("class") switch { "Insecta"=>"Insect","Aves"=>"Bird",_=>"Animal" },
                _=>null
            };
            if(group!=null) species.TryAdd(id,new(id,name,group));
        }
        return species.Values.OrderBy(x=>x.Group).ThenBy(x=>x.Name).ToArray();
    }
}
