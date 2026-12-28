using System;
using System.Collections;
using System.Reflection;
using MelonLoader;
using MelonLoader.Preferences;
#if MONO
using ScheduleOne.NPCs;
#else
using Il2CppScheduleOne.NPCs;
#endif

namespace HighBaller;

public static class Config
{
    private static MelonPreferences_Category _dealOptimizerCategory;

    internal static MelonPreferences_Entry<float> MinSuccessProbability;

    internal static MelonPreferences_Entry<bool> PriceOptimizationEnabled;

    internal static MelonPreferences_Entry<bool> CounterOfferDarkModeEnabled;


    private static MelonPreferences_Category _dealOptimizerCategoryAutomation;

    internal static MelonPreferences_Entry<bool> AutoCounterOfferEnabled;

    internal static MelonPreferences_Entry<bool> AutoContractAcceptedEnabled;

    internal static MelonPreferences_Entry<DealWindow> AutoContractAcceptedWindow;

    internal static MelonPreferences_Entry<bool> IncreaseQuantityEnabled;

    internal static MelonPreferences_Entry<bool> RoundQuantityToNearest5;

    internal static MelonPreferences_Entry<bool> AutoHandoverEnabled;

    internal static MelonPreferences_Entry<bool> AlwaysAcceptCounterOffersEnabled;


    private static MelonPreferences_Category _dealOptimizerCategoryFeatures;

    internal static MelonPreferences_Entry<bool> DelayAutoResponseDuringSave;

    internal static MelonPreferences_Entry<bool> DebugModeEnabled;

    private static MelonPreferences_Entry<S1APINPCHandling> _customNpcHandling;


    private static bool _s1APIResolved;

    private static Type _s1APINpcType;

    private static FieldInfo _s1NpcField;

    private static FieldInfo _isCustomField;

    private static FieldInfo _allField;

    // Mod managers such as ModsApp match a category to its mod by name, so every category title starts
    // with this build's melon name ("HighBaller (Mono)" on the alternate branch). The identifiers and
    // the HighBaller_IL2CPP prefix are what the settings file uses on both builds: don't rename them.
    private static MelonPreferences_Category CreateCategory(string identifier, string title)
    {
        return MelonPreferences.CreateCategory(identifier, Main.MelonName + ": " + title);
    }

    public static void Initialize()
    {
        _dealOptimizerCategory = CreateCategory("HighBaller_IL2CPP", "Pricing");
        MinSuccessProbability = _dealOptimizerCategory.CreateEntry("MinSuccessProbability", 0.98f,
            "Minimum success chance",
            "Lowest acceptance chance a suggested or automatic counteroffer may have (0.98 = 98%).",
            validator: new ValueRange<float>(0f, 0.99f));
        PriceOptimizationEnabled = _dealOptimizerCategory.CreateEntry("PriceOptimizationEnabled", false,
            "Price optimisation",
            "Adds the best price, expected revenue and units needed to Sales Information in the Products app.");
        CounterOfferDarkModeEnabled = _dealOptimizerCategory.CreateEntry("CounterOfferDarkModeEnabled", true,
            "Dark counteroffer readout", "Dark background for the odds shown on the counteroffer screen.");

        _dealOptimizerCategoryAutomation = CreateCategory("HighBaller_IL2CPP_Automation", "Automation");
        AutoCounterOfferEnabled = _dealOptimizerCategoryAutomation.CreateEntry("AutoCounterOfferEnabled", false,
            "Auto counteroffer", "Sends the best counteroffer as soon as a customer messages you.");
        AutoContractAcceptedEnabled = _dealOptimizerCategoryAutomation.CreateEntry("AutoContractAcceptedEnabled", false,
            "Auto schedule deals", "Books accepted deals in the time window below.");
        AutoContractAcceptedWindow = _dealOptimizerCategoryAutomation.CreateEntry("AutoDealWindow",
            DealWindow.LateNight,
            "Deal time window",
            "Current uses the window you're in, or the next one if it's too close to its cutoff.",
            oldIdentifier: "AutoContractAcceptedWindow");
        AlwaysAcceptCounterOffersEnabled = _dealOptimizerCategoryAutomation.CreateEntry(
            "AlwaysAcceptCounterOffersEnabled", false, "Always accept counteroffers",
            "Cheat: customers accept every counteroffer, whatever the price or quantity.");
        IncreaseQuantityEnabled = _dealOptimizerCategoryAutomation.CreateEntry("IncreaseQuantityEnabled", false,
            "Raise quantity",
            "Raises the counteroffer quantity while the best price keeps going up, to the customer's maximum spend.");
        RoundQuantityToNearest5 = _dealOptimizerCategoryAutomation.CreateEntry("RoundQuantityToNearest5", false,
            "Round quantity to 5",
            "Rounds the counteroffer quantity to a multiple of 5, if the odds stay above your minimum.");
        AutoHandoverEnabled = _dealOptimizerCategoryAutomation.CreateEntry("AutoHandoverEnabled", false,
            "Auto handover", "Picks the packages from your inventory and completes the deal for you.");

        _dealOptimizerCategoryFeatures = CreateCategory("HighBaller_IL2CPP_Features", "Advanced");
        DelayAutoResponseDuringSave = _dealOptimizerCategoryFeatures.CreateEntry("DelayAutoResponseDuringSave", true,
            "Wait while loading", "Holds automatic actions until the game has finished loading.");
        DebugModeEnabled = _dealOptimizerCategoryFeatures.CreateEntry("DebugModeEnabled", false, "Debug logging",
            "Writes detailed lines to the log. Turn it on before reporting a bug.");
        _customNpcHandling = _dealOptimizerCategoryFeatures.CreateEntry("S1APINPCHandling", S1APINPCHandling.Include,
            "Custom NPCs (S1API)",
            "Include: treat them like other customers. NoAutomation: no automatic actions. Exclude: ignore them.",
            oldIdentifier: "CustomNPCHandling");
    }

    public static S1APINPCHandling GetCustomNpcMode(NPC npc)
    {
        if (npc == null || _customNpcHandling.Value == S1APINPCHandling.Include) return S1APINPCHandling.Include;

        try
        {
            if (!TryResolveS1ApiMembers() || _allField.GetValue(null) is not IEnumerable allNpcs)
                return S1APINPCHandling.Include;

            foreach (var entry in allNpcs)
            {
                if (entry == null) continue;

                var s1NpcValue = _s1NpcField.GetValue(entry);
                if (s1NpcValue is not NPC candidateNpc || candidateNpc != npc) continue;

                var isCustomValue = _isCustomField.GetValue(entry);
                return isCustomValue is true ? _customNpcHandling.Value : S1APINPCHandling.Include;
            }
        }
        catch (Exception ex)
        {
            Main.Log("GetCustomNpcMode error: " + ex.Message, false, true);
        }

        return S1APINPCHandling.Include;
    }

    private static bool TryResolveS1ApiMembers()
    {
        if (_s1APIResolved)
            return _s1APINpcType != null && _s1NpcField != null && _isCustomField != null && _allField != null;

        _s1APIResolved = true;

        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        foreach (var assembly in assemblies)
        {
            _s1APINpcType = assembly.GetType("S1API.Entities.NPC");
            if (_s1APINpcType != null) break;
        }

        if (_s1APINpcType == null) return false;

        _s1NpcField = _s1APINpcType.GetField("S1NPC",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        _isCustomField = _s1APINpcType.GetField("IsCustomNPC",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        _allField = _s1APINpcType.GetField("All", BindingFlags.Static | BindingFlags.Public);

        Main.Log(
            $"S1API detected: NPC type={_s1APINpcType.FullName}, S1NPC={_s1NpcField != null}, IsCustomNPC={_isCustomField != null}, All={_allField != null}",
            false, false, true);

        return _s1NpcField != null && _isCustomField != null && _allField != null;
    }
}

public enum DealWindow
{
    Morning = 1,
    Afternoon,
    Night,
    LateNight,
    Current,
}

// ReSharper disable once InconsistentNaming
public enum S1APINPCHandling
{
    Include = 0,
    NoAutomation,
    Exclude,
}