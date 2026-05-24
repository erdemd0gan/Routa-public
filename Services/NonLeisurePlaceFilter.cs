using Routa.DTOs;

namespace Routa.Services;

/// <summary>
/// GPT/DB'ye güvenmeden, Google tipleri ve isimden bariz olmayan mekanları eler.
/// Eski Redis önbelleğinde tip alanları boş olsa bile isim eşleşmesi çalışır.
/// </summary>
public static class NonLeisurePlaceFilter
{
    private static readonly HashSet<string> BlockedNormalizedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "hospital", "medical_lab", "doctor", "dentist", "dental_clinic", "physiotherapist",
        "pharmacy", "drugstore", "veterinary_care", "mosque", "church", "synagogue",
        "hindu_temple", "place_of_worship", "cemetery", "funeral_home",
        "school", "primary_school", "secondary_school", "university", "kindergarten",
        "bus_stop", "bus_station", "light_rail_station", "subway_station", "train_station", "transit_station",
        "railway_station", "rail_station", "train_depot", "ferry_terminal", "airport",
        "atm", "bank", "accounting", "lawyer", "local_government_office", "post_office",
        "police", "fire_station", "embassy", "courthouse", "city_hall", "car_dealer",
        "car_repair", "gas_station", "parking", "storage", "warehouse", "storage_facility",
        "real_estate_agency", "general_contractor",

        // "aktivite" olmayan: seyahat/taşımacılık & konaklama (yalnızca otel ise)
        "travel_agency", "tour_agency",
        "lodging", "hotel", "motel", "hostel", "resort_hotel", "bed_and_breakfast"
    };

    private static readonly HashSet<string> LeisureHintTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        // Eğer bir yer hem lodging hem de aşağıdaki tiplerden birine sahipse (örn. otel restoranı),
        // "otel" olarak bloklamıyoruz.
        "restaurant", "cafe", "coffee_shop", "bar", "pub", "night_club",
        "spa", "movie_theater", "museum", "tourist_attraction", "art_gallery",
        "shopping_mall", "park"
    };

    /// <summary>
    /// DB'de yanlışlıkla <c>ExcludedFromLeisureRouting</c> işaretlenmiş; Google ise bariz gezi tipi dönen kayıtları
    /// keşif listesinde tutmak için (OpenAI/DB gürültüsü sonrası 3–8 kayda düşmeyi azaltır).
    /// </summary>
    private static readonly HashSet<string> LeisureGoogleTypeSignals = new(StringComparer.OrdinalIgnoreCase)
    {
        "restaurant", "meal_restaurant", "meal_takeaway", "meal_delivery", "fast_food_restaurant",
        "food", "cafe", "coffee_shop", "bakery", "dessert_shop", "ice_cream_shop",
        "bar", "pub", "wine_bar", "night_club",
        "shopping_mall", "clothing_store", "book_store", "market", "department_store",
        "park", "national_park", "hiking_area", "dog_park", "garden", "botanical_garden",
        "museum", "art_gallery", "historical_landmark", "tourist_attraction", "cultural_center",
        "performing_arts_theater", "movie_theater", "theater", "library",
        "amusement_park", "zoo", "aquarium", "bowling_alley", "casino", "stadium", "amusement_center",
        "spa", "gym", "gymnasium", "fitness_center", "sports_complex", "athletic_field",
        "ski_resort", "golf_course", "water_park", "ice_skating_rink", "marina", "beach",
        "ferris_wheel", "observation_deck", "visitor_center", "plaza", "town_square"
    };

    /// <summary>Google primary/types ile bariz gezi-yemek-alışveriş sinyali var mı?</summary>
    public static bool HasLeisureGoogleTypeSignal(PlaceDto p)
    {
        if (!string.IsNullOrWhiteSpace(p.GooglePrimaryType) &&
            LeisureGoogleTypeSignals.Contains(NormalizeTypeToken(p.GooglePrimaryType)))
            return true;

        if (p.GoogleTypes is not { Count: > 0 })
            return false;

        foreach (var t in p.GoogleTypes)
        {
            if (string.IsNullOrWhiteSpace(t)) continue;
            if (LeisureGoogleTypeSignals.Contains(NormalizeTypeToken(t)))
                return true;
        }

        return false;
    }

    /// <summary>Bariz gezi/öneri dışı mekan — listeden çıkarılmalı.</summary>
    public static bool ShouldExclude(PlaceDto p)
    {
        if (string.IsNullOrWhiteSpace(p.Id))
            return true;

        var allTypes = EnumerateAllTypes(p).ToList();

        // Konaklama: sadece "otel/lodging" ise dışla; ama restoran/kafe vb. sinyali varsa bırak.
        if (LooksLikePureLodging(allTypes))
            return true;

        if (MatchesBlockedGoogleType(p.GooglePrimaryType))
            return true;

        foreach (var t in p.GoogleTypes)
        {
            if (MatchesBlockedGoogleType(t))
                return true;
        }

        return MatchesBlockedName(p.Name) || MatchesBlockedName(p.Address);
    }

    private static IEnumerable<string> EnumerateAllTypes(PlaceDto p)
    {
        if (!string.IsNullOrWhiteSpace(p.GooglePrimaryType))
            yield return p.GooglePrimaryType!;
        if (p.GoogleTypes is { Count: > 0 })
        {
            foreach (var t in p.GoogleTypes)
            {
                if (string.IsNullOrWhiteSpace(t)) continue;
                yield return t;
            }
        }
    }

    private static bool LooksLikePureLodging(List<string> types)
    {
        if (types.Count == 0) return false;

        var normalized = types.Select(NormalizeTypeToken).ToList();
        bool hasLodging = normalized.Any(t =>
            t is "lodging" or "hotel" or "motel" or "hostel" or "resort_hotel" or "bed_and_breakfast");
        if (!hasLodging) return false;

        // Restoran/kafe/bar gibi “gezilebilir” alt işletme sinyali varsa bloklama.
        bool hasLeisureHint = normalized.Any(t => LeisureHintTypes.Contains(t));
        return !hasLeisureHint;
    }

    private static bool MatchesBlockedGoogleType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var n = NormalizeTypeToken(raw);
        if (BlockedNormalizedTypes.Contains(n))
            return true;

        // Alt tür eşleşmesi: "hospital_..." vb.
        foreach (var blocked in BlockedNormalizedTypes)
        {
            if (n.StartsWith(blocked + "_", StringComparison.OrdinalIgnoreCase) ||
                n == blocked)
                return true;
        }

        if (n.Contains("hospital", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("mosque", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("pharmacy", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("church", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("synagogue", StringComparison.OrdinalIgnoreCase))
            return true;

        // Transit/istasyon türevleri (Google bazen farklı token döndürebiliyor)
        if ((n.Contains("station", StringComparison.OrdinalIgnoreCase) ||
             n.Contains("terminal", StringComparison.OrdinalIgnoreCase) ||
             n.Contains("transit", StringComparison.OrdinalIgnoreCase)) &&
            (n.Contains("train", StringComparison.OrdinalIgnoreCase) ||
             n.Contains("rail", StringComparison.OrdinalIgnoreCase) ||
             n.Contains("bus", StringComparison.OrdinalIgnoreCase) ||
             n.Contains("metro", StringComparison.OrdinalIgnoreCase) ||
             n.Contains("subway", StringComparison.OrdinalIgnoreCase) ||
             n.Contains("tram", StringComparison.OrdinalIgnoreCase) ||
             n.Contains("ferry", StringComparison.OrdinalIgnoreCase) ||
             n.Contains("airport", StringComparison.OrdinalIgnoreCase)))
            return true;

        return false;
    }

    private static string NormalizeTypeToken(string raw)
    {
        return raw.Trim()
            .ToLowerInvariant()
            .Replace(" ", "_", StringComparison.Ordinal);
    }

    private static bool MatchesBlockedName(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var s = text.ToLowerInvariant();
        // Türkçe / İngilizce — bariz olmayan yerler
        string[] needles =
        {
            "hastane", "hospital", "medical park", "medicana", "memorial", "acıbadem",
            "liv hospital", "sağlık grubu", "tıp merkezi", "check up",
            "camii", "cami ", " mosque", "mescit", "kilise", "synagogue",
            "ilkokul", "ortaokul", "lisesi", "üniversitesi", "üniversite ",
            "anaokulu", "kreş", "kres ",
            "durak", "bus stop", "otobüs durağı", "metro giriş",
            "yht", "hızlı tren", "hizli tren", "tren gar", "garı", "gar ", "istasyon", "station", "terminal",
            "eczane", "pharmacy", "veteriner",
            "noter", "vergi dairesi", "karakol", "emniyet müdürlüğü",
            "belediye başkanlığı", " nüfus müdürlüğü",

            // Konaklama / tur operatörü / acente isimleri (marka ve açık sinyaller)
            "otel", " hotel", "lodging",
            "setur", "seyahat acentesi", "travel agency", "tur operat", "tour operator"
        };

        foreach (var needle in needles)
        {
            if (s.Contains(needle, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
