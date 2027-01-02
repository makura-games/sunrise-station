using System.Linq;
using Content.Shared._Sunrise.Surveys;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Surveys.UI;

public sealed partial class SurveyWindow
{
    private PetitionRequestEvent? _petitionRequest;
    private string _proposalTitle = "";
    private string _proposalBody = "";

    public event Action<PetitionRequestEvent>? PetitionsRequested;

    private PetitionPage? _firstPetitions;
    private int _petitionTotal;
    private int _petitionPage;
    private bool _own;
    private readonly Dictionary<Guid, Action<PetitionItem?, string>> _updates = new();

    private void SelectPetitions(bool own)
    {
        if (_own == own)
            return;

        _own = own;
        RequestPetitions(new PetitionRequestEvent(PetitionAction.List, 0));
    }

    private void RequestPetitions(PetitionRequestEvent request)
    {
        if (_petitionRequest != null || _savedScroll != null && request.Action != PetitionAction.List)
            return;

        if (request.Action == PetitionAction.List)
        {
            if (request.Page == 0 && _firstPetitions != null)
            {
                RenderPetitions(_firstPetitions, 0);
                return;
            }

            if (_savedScroll == null)
            {
                ClearPage();
                SelectTab(Section.Petitions, Loc.GetString("sunrise-petitions-title"));
                Body.AddChild(SurveyQuestionControl.Plain(Loc.GetString("sunrise-surveys-loading"), true));
            }
        }

        _petitionRequest = request;
        SetBusy(true);
        if (request.Action == PetitionAction.Propose)
            ProposalButton.Disabled = BackButton.Disabled = true;
        PetitionsRequested?.Invoke(request);
    }

    private void AddPageButton(string text, Action action)
    {
        var button = new Button { Text = text, MinHeight = 40, MinWidth = 160, HorizontalAlignment = HAlignment.Right };
        button.OnPressed += _ => action();
        Body.AddChild(button);
    }

    public void ShowPetitions(PetitionResponseEvent response)
    {
        if (_petitionRequest is not { } request)
            return;

        _petitionRequest = null;
        SetBusy(false);
        var signature = request.Action is PetitionAction.Sign or PetitionAction.Withdraw;
        if (response.Data is not { } data)
        {
            _savedScroll = null;
            if (request.Action == PetitionAction.Propose)
                ProposalButton.Disabled = BackButton.Disabled = false;
            else
                RetryButton.Visible = true;

            var error = response.Result switch
            {
                SurveyResult.InsufficientPlaytime => Loc.GetString("sunrise-petitions-playtime"),
                SurveyResult.AlreadySubmitted => Loc.GetString("sunrise-petitions-pending"),
                SurveyResult.Closed => Loc.GetString("sunrise-petitions-closed"),
                SurveyResult.RateLimited => Loc.GetString("sunrise-surveys-rate"),
                SurveyResult.Invalid => Loc.GetString("sunrise-petitions-invalid"),
                _ => Loc.GetString("sunrise-petitions-error"),
            };
            if (signature && _updates.TryGetValue(request.Id, out var failed))
                failed(null, error);
            else
                Message(error);
            return;
        }

        if (request.Page == 0)
            _firstPetitions = data;
        else if (signature)
            _firstPetitions = null;
        UpdateCounts(data.Total);
        if (signature)
        {
            var current = data.Items.FirstOrDefault(p => p.Id == request.Id);
            if (_updates.TryGetValue(request.Id, out var update))
            {
                update(current, current == null ? Loc.GetString("sunrise-petitions-closed") :
                    current.Signed ? Loc.GetString("sunrise-petitions-signed") : Loc.GetString("sunrise-petitions-withdrawn"));
            }
            return;
        }

        if (request.Action == PetitionAction.Propose)
            _own = true;

        RenderPetitions(data, request.Page);
    }

    private void RenderPetitions(PetitionPage data, int page)
    {
        var count = _own ? data.OwnTotal : data.Total;
        void Load(int number) => RequestPetitions(new PetitionRequestEvent(PetitionAction.List, number));
        if (page > 0 && page * PetitionPage.Size >= count)
        {
            Load(0);
            return;
        }

        PrepareList();
        _updates.Clear();
        _petitionPage = page;
        SelectTab(Section.Petitions, Loc.GetString("sunrise-petitions-title"));
        RetryButton.Visible = PetitionFilters.Visible = true;
        PublicButton.Text = Loc.GetString("sunrise-petitions-public", ("count", data.Total));
        OwnButton.Text = Loc.GetString("sunrise-petitions-own", ("count", data.OwnTotal));
        // При переносе PageContent между вкладками BaseButton.ExitedTree сбрасывает группу.
        PublicButton.Group = OwnButton.Group = new ButtonGroup(false);
        (_own ? OwnButton : PublicButton).Pressed = true;
        NewPetitionButton.Visible = !data.Pending;
        if (data.Pending)
            _proposalTitle = _proposalBody = "";

        if (count == 0)
        {
            Body.AddChild(Card(SurveyQuestionControl.Plain(_own
                ? Loc.GetString("sunrise-petitions-own-empty")
                : Loc.GetString("sunrise-petitions-empty"), true)));
        }

        if (_own)
        {
            foreach (var proposal in data.Proposals)
            {
                AddProposal(proposal);
            }
        }
        else
        {
            foreach (var item in data.Items)
            {
                AddPetition(item, page);
            }
        }

        if (page > 0)
            AddPageButton(Loc.GetString("sunrise-surveys-previous"), () => Load(page - 1));
        if ((page + 1) * PetitionPage.Size < count)
            AddPageButton(Loc.GetString("sunrise-surveys-next"), () => Load(page + 1));
    }

    private void AddProposal(PetitionProposal proposal)
    {
        var card = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 10 };
        var header = new BoxContainer { SeparationOverride = 12 };
        header.AddChild(SurveyQuestionControl.Strong(proposal.Title));
        header.AddChild(new Label { Text = proposal.Created });
        card.AddChild(header);
        var state = proposal.State switch
        {
            "pending" => Loc.GetString("sunrise-petitions-reviewing"),
            "active" => Loc.GetString("sunrise-petitions-active"),
            "paused" => Loc.GetString("sunrise-petitions-paused"),
            "rejected" => Loc.GetString("sunrise-petitions-rejected"),
            _ => Loc.GetString("sunrise-petitions-finished"),
        };
        card.AddChild(new Label
        {
            Text = state,
            FontColorOverride = Color.FromHex(proposal.State switch
            {
                "pending" => "#E7BC79",
                "active" => "#91D6A3",
                "rejected" => "#FF968A",
                _ => "#CBCBD2",
            }),
        });
        card.AddChild(SurveyQuestionControl.Plain(proposal.Description));
        if (proposal.Goal > 0 && proposal.State is "active" or "paused" or "closed")
        {
            card.AddChild(new ProgressBar { MaxValue = proposal.Goal, Value = Math.Min(proposal.Signatures, proposal.Goal) });
            card.AddChild(SurveyQuestionControl.Plain(Progress(proposal.Signatures, proposal.Goal)));
        }
        Body.AddChild(Card(card));
    }

    private static string Progress(int count, int goal) =>
        Loc.GetString("sunrise-petitions-progress", ("count", count), ("goal", goal));

    private void AddPetition(PetitionItem item, int page)
    {
        var content = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 10 };
        Body.AddChild(Card(content));
        content.AddChild(SurveyQuestionControl.Strong(item.Title));
        var author = item.Author switch
        {
            null => Loc.GetString("sunrise-petitions-staff"),
            "" => Loc.GetString("sunrise-petitions-player"),
            _ => item.Author,
        };
        content.AddChild(SurveyQuestionControl.Plain(Loc.GetString("sunrise-petitions-by", ("author", author)), true));
        content.AddChild(SurveyQuestionControl.Plain(item.Description));
        var bar = new ProgressBar { MaxValue = item.Goal, HorizontalExpand = true };
        content.AddChild(bar);
        if (item.MinPlaytimeSeconds > 0)
        {
            content.AddChild(SurveyQuestionControl.Plain(Loc.GetString("sunrise-petitions-minimum",
                ("time", TimeSpan.FromSeconds(item.MinPlaytimeSeconds).ToString("c"))), true));
        }

        var footer = new BoxContainer { SeparationOverride = 12 };
        content.AddChild(footer);
        var progress = new Label { VerticalAlignment = VAlignment.Center };
        var note = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        footer.AddChild(progress);
        footer.AddChild(note);
        var action = PetitionAction.Sign;
        var button = new Button { MinHeight = 40, MinWidth = 160 };
        footer.AddChild(button);
        button.OnPressed += _ =>
        {
            if (_petitionRequest != null || _savedScroll != null)
                return;

            button.Disabled = true;
            note.SetMessage(Loc.GetString("sunrise-surveys-loading"));
            RequestPetitions(new PetitionRequestEvent(action, page, item.Id));
        };

        void Update(PetitionItem? current, string message)
        {
            button.Disabled = false;
            if (current != null)
            {
                bar.Value = Math.Min(current.Signatures, current.Goal);
                progress.Text = Progress(current.Signatures, current.Goal);
                action = current.Signed ? PetitionAction.Withdraw : PetitionAction.Sign;
                button.Text = current.Signed ? Loc.GetString("sunrise-petitions-withdraw") : Loc.GetString("sunrise-petitions-sign");
                button.Disabled = !current.Signed && (current.Paused || !current.Eligible);
                if (current.Paused)
                    message = Loc.GetString("sunrise-petitions-paused");
                else if (!current.Eligible && !current.Signed)
                    message = Loc.GetString("sunrise-petitions-playtime");
                else if (current.Signatures >= current.Goal)
                    message = Loc.GetString("sunrise-petitions-reached");
            }

            note.SetMessage(message);
        }

        _updates[item.Id] = Update;
        Update(item, "");
    }

    private void ShowProposal()
    {
        ClearPage();
        Detail(Loc.GetString("sunrise-petitions-propose"),
            () => RequestPetitions(new PetitionRequestEvent(PetitionAction.List, _petitionPage)), 780, 690);
        Footer.Visible = ProposalButton.Visible = true;
        var content = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 12 };
        Body.AddChild(Card(content));
        content.AddChild(SurveyQuestionControl.Plain(Loc.GetString("sunrise-petitions-review"), true));
        content.AddChild(SurveyQuestionControl.Strong(Loc.GetString("sunrise-petitions-subject")));
        var title = new LineEdit { Text = _proposalTitle };
        content.AddChild(title);
        content.AddChild(SurveyQuestionControl.Strong(Loc.GetString("sunrise-petitions-body")));
        var description = new TextEdit { SetHeight = 210, TextRope = new Rope.Leaf(_proposalBody) };
        content.AddChild(Card(description, true));
        var counter = new Label { HorizontalAlignment = HAlignment.Right };
        content.AddChild(counter);

        void RefreshProposal()
        {
            _proposalTitle = title.Text;
            _proposalBody = SurveyQuestionControl.CountText(description, counter, 1500);
            ProposalButton.Disabled = _petitionRequest != null || string.IsNullOrWhiteSpace(_proposalTitle) || string.IsNullOrWhiteSpace(_proposalBody) ||
                            _proposalTitle.EnumerateRunes().Count() > 120;
        }

        title.OnTextChanged += _ => RefreshProposal();
        description.OnTextChanged += _ => RefreshProposal();
        RefreshProposal();
    }
}
