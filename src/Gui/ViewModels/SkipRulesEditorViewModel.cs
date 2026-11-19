using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using NicheImageRipper.Sdk.Configuration;
using ReactiveUI;

namespace NicheImageRipper.Gui.ViewModels;

/// <summary>
///     Editable copy of the skip rules. Nothing is applied until the caller reads <see cref="BuildSkipRules"/>, so
///     cancelling the dialog leaves the real config untouched.
/// </summary>
public class SkipRulesEditorViewModel : ViewModelBase
{
    public ObservableCollection<SkipRuleViewModel> Rules { get; }

    public SkipRuleViewModel? SelectedRule
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasSelectedRule));
        }
    }

    public bool HasSelectedRule => SelectedRule is not null;

    public string ErrorMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "";

    public ReactiveCommand<Unit, Unit> AddRuleCommand { get; }
    public ReactiveCommand<Unit, Unit> RemoveRuleCommand { get; }

    public SkipRulesEditorViewModel() : this([])
    {
    }

    public SkipRulesEditorViewModel(IReadOnlyList<SkipRule> rules)
    {
        Rules = new ObservableCollection<SkipRuleViewModel>(rules.Select(r => new SkipRuleViewModel(r)));
        SelectedRule = Rules.FirstOrDefault();

        AddRuleCommand = ReactiveCommand.Create(AddRule);
        var canRemove = this.WhenAnyValue(x => x.SelectedRule).Select(rule => rule is not null);
        RemoveRuleCommand = ReactiveCommand.Create(RemoveSelectedRule, canRemove);
    }

    private void AddRule()
    {
        var rule = new SkipRuleViewModel(new SkipRule
        {
            Name = $"Rule {Rules.Count + 1}",
            Conditions = [new SkipRuleCondition()],
        });
        Rules.Add(rule);
        SelectedRule = rule;
    }

    private void RemoveSelectedRule()
    {
        if (SelectedRule is null)
        {
            return;
        }

        var index = Rules.IndexOf(SelectedRule);
        Rules.RemoveAt(index);
        SelectedRule = Rules.Count == 0 ? null : Rules[Math.Min(index, Rules.Count - 1)];
    }

    /// <summary>Checks every rule; on failure selects the offending rule and sets <see cref="ErrorMessage"/>.</summary>
    public bool Validate()
    {
        foreach (var rule in Rules)
        {
            if (rule.Build().Validate() is { } error)
            {
                SelectedRule = rule;
                ErrorMessage = $"{rule.DisplayName}: {error}";
                return false;
            }
        }

        ErrorMessage = "";
        return true;
    }

    public List<SkipRule> BuildSkipRules() => Rules.Select(r => r.Build()).ToList();
}

public class SkipRuleViewModel : ViewModelBase
{
    public static IReadOnlyList<SkipRuleMatchMode> MatchModes { get; } = Enum.GetValues<SkipRuleMatchMode>();

    public string Name
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(DisplayName));
        }
    }

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "(unnamed)" : Name;

    public bool Enabled
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ListOpacity));
        }
    }

    /// <summary>Dims disabled rules in the rule list.</summary>
    public double ListOpacity => Enabled ? 1 : 0.5;

    public SkipRuleMatchMode Match
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<SkipRuleConditionViewModel> Conditions { get; }

    public ReactiveCommand<Unit, Unit> AddConditionCommand { get; }

    public SkipRuleViewModel(SkipRule rule)
    {
        Name = rule.Name;
        Enabled = rule.Enabled;
        Match = rule.Match;
        Conditions = new ObservableCollection<SkipRuleConditionViewModel>(
            rule.Conditions.Select(c => new SkipRuleConditionViewModel(c, RemoveCondition)));
        AddConditionCommand = ReactiveCommand.Create(
            () => Conditions.Add(new SkipRuleConditionViewModel(new SkipRuleCondition(), RemoveCondition)));
    }

    private void RemoveCondition(SkipRuleConditionViewModel condition) => Conditions.Remove(condition);

    public SkipRule Build() => new()
    {
        Name = Name.Trim(),
        Enabled = Enabled,
        Match = Match,
        Conditions = Conditions.Select(c => c.Build()).ToList(),
    };
}

public class SkipRuleConditionViewModel : ViewModelBase
{
    public static IReadOnlyList<SkipRuleField> Fields { get; } = Enum.GetValues<SkipRuleField>();
    public static IReadOnlyList<SkipRuleOperator> Operators { get; } = Enum.GetValues<SkipRuleOperator>();

    public bool Negate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public SkipRuleField Field
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ValuePlaceholder));
        }
    }

    public SkipRuleOperator Operator
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ValuePlaceholder));
        }
    }

    public string Value
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ValuePlaceholder => (Field, Operator) switch
    {
        (SkipRuleField.StatusCode, SkipRuleOperator.Equals) => "403, 404, 500-599",
        (_, SkipRuleOperator.Regex) => "Regular expression (case-insensitive)",
        (SkipRuleField.Host, _) => "i.example.com",
        (SkipRuleField.Site, _) => "pixiv",
        _ => "Text (case-insensitive)",
    };

    public ReactiveCommand<Unit, Unit> RemoveCommand { get; }

    public SkipRuleConditionViewModel(SkipRuleCondition condition, Action<SkipRuleConditionViewModel> remove)
    {
        Negate = condition.Negate;
        Field = condition.Field;
        Operator = condition.Operator;
        Value = condition.Value;
        RemoveCommand = ReactiveCommand.Create(() => remove(this));
    }

    public SkipRuleCondition Build() => new()
    {
        Negate = Negate,
        Field = Field,
        Operator = Operator,
        Value = Value.Trim(),
    };
}
