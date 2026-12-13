using System;
using System.Linq;
using FolkerKinzel.VCards;
using FolkerKinzel.VCards.Models.Properties;

namespace AsterMail.Models;

public sealed class AddressBookContact
{
    public AddressBookContact(string filePath, VCard card)
    {
        FilePath = filePath;
        Card = card;
    }

    public string FilePath { get; }

    public VCard Card { get; }

    public string DisplayName
    {
        get
        {
            var displayName = Card.DisplayNames?.OfType<TextProperty>().FirstOrDefault()?.Value;
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                return displayName;
            }

            var email = Card.EMails?.OfType<TextProperty>().FirstOrDefault()?.Value;
            return string.IsNullOrWhiteSpace(email) ? "名前未設定" : email;
        }
    }

    public string EmailAddresses =>
        string.Join(Environment.NewLine, Card.EMails?.OfType<TextProperty>()
            .Select(property => property.Value) ?? []);

    public string PhoneNumbers =>
        string.Join(Environment.NewLine, Card.Phones?.OfType<TextProperty>()
            .Select(property => property.Value) ?? []);

    public string Organization =>
        Card.Organizations?.OfType<OrgProperty>().FirstOrDefault()?.Value.ToString()
        ?? string.Empty;

    public string Title =>
        string.Join(Environment.NewLine, Card.Titles?.OfType<TextProperty>()
            .Select(property => property.Value) ?? []);

    public string Notes =>
        string.Join(Environment.NewLine, Card.Notes?.OfType<TextProperty>()
            .Select(property => property.Value) ?? []);

    public override string ToString() => DisplayName;
}
