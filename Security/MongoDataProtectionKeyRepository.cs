using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend.Security;

internal sealed class MongoDataProtectionKeyRepository(IMongoDatabase database) : IXmlRepository
{
    private readonly IMongoCollection<BsonDocument> _keys =
        database.GetCollection<BsonDocument>("aspNetDataProtectionKeys");

    public IReadOnlyCollection<XElement> GetAllElements() =>
        _keys.Find(FilterDefinition<BsonDocument>.Empty)
            .Project(Builders<BsonDocument>.Projection.Include("xml").Exclude("_id"))
            .ToList()
            .Select(document => XElement.Parse(document["xml"].AsString))
            .ToArray();

    public void StoreElement(XElement element, string friendlyName) =>
        _keys.InsertOne(new BsonDocument
        {
            { "name", friendlyName },
            { "xml", element.ToString(SaveOptions.DisableFormatting) }
        });
}
