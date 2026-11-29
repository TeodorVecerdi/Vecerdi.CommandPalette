// Source: https://github.com/microsoft/PowerToys/blob/d66fac3c3c486a750743d7b1f240df001e1e9224/src/modules/launcher/Plugins/Microsoft.PowerToys.Run.Plugin.Calculator/CalculateEngine.cs

using System;
using System.Collections.Generic;
using System.Globalization;
using Mages.Core;
using Vecerdi.CommandPalette.Math.Settings;

namespace Vecerdi.CommandPalette.Math.Helpers;

// Settings are read on use: during an import the palette hands out a default that it replaces once the settings asset loads.
public class MathEngine(Func<MathPluginSettings> getSettings) {
    private readonly Engine m_MagesEngine = new(new Configuration {
        Scope = new Dictionary<string, object> {
            { "e", System.Math.E }, // e is not contained in the default mages engine
        },
    });

    /// <summary>
    /// Interpret
    /// </summary>
    /// <param name="cultureInfo">Use CultureInfo.CurrentCulture if something is user facing</param>
    public CalculateResult? Interpret(string input, CultureInfo cultureInfo) {
        if (!MathPluginHelper.InputValid(input)) {
            return null;
        }

        // mages has quirky log representation
        // mage has log == ln vs log10
        input = input.Replace("log(", "log10(").Replace("ln(", "log(");

        var result = m_MagesEngine.Interpret(input);

        // This could happen for some incorrect queries, like pi(2)
        if (result == null) {
            return null;
        }

        if (string.IsNullOrEmpty(result?.ToString())) {
            return null;
        }

        var decimalResult = Convert.ToDecimal(result, cultureInfo);
        var roundedResult = Round(decimalResult, getSettings().DisplayDecimalPlaces);

        return new CalculateResult {
            Result = Round(decimalResult, getSettings().CopyDecimalPlaces),
            RoundedResult = roundedResult,
        };
    }

    public static decimal Round(decimal value, int digits) {
        return System.Math.Round(value, digits, MidpointRounding.AwayFromZero);
    }
}
