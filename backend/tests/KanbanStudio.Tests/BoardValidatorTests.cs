using KanbanStudio.Api.Data;
using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Models;
using KanbanStudio.Api.Services;

namespace KanbanStudio.Tests;

public class BoardValidatorTests
{
    private static readonly BoardLimitsOptions Limits = new();

    [Fact]
    public void SampleBoard_IsValid()
    {
        Assert.Empty(BoardValidator.Validate(BoardSeed.Create(), Limits));
    }

    [Fact]
    public void MissingColumnsOrCards_IsInvalid()
    {
        Assert.NotEmpty(BoardValidator.Validate(null, Limits));
        Assert.NotEmpty(BoardValidator.Validate(new BoardData { Columns = [], Cards = null! }, Limits));
    }

    [Fact]
    public void CardListedInColumnButMissing_IsInvalid()
    {
        var board = BoardSeed.Create();
        board.Columns[0].CardIds.Add("card-ghost");

        Assert.Contains(BoardValidator.Validate(board, Limits), e => e.Contains("card-ghost"));
    }

    [Fact]
    public void CardInNoColumn_IsInvalid()
    {
        var board = BoardSeed.Create();
        board.Cards["card-orphan"] = new Card { Id = "card-orphan", Title = "Orphan" };

        Assert.Contains(BoardValidator.Validate(board, Limits), e => e.Contains("not in any column"));
    }

    [Fact]
    public void CardInTwoColumns_IsInvalid()
    {
        var board = BoardSeed.Create();
        board.Columns[1].CardIds.Add("card-1");

        Assert.Contains(BoardValidator.Validate(board, Limits), e => e.Contains("more than one place"));
    }

    [Fact]
    public void DuplicateColumnIds_AreInvalid()
    {
        var board = BoardSeed.Create();
        board.Columns[1].Id = board.Columns[0].Id;

        Assert.Contains(BoardValidator.Validate(board, Limits), e => e.Contains("more than once"));
    }

    [Fact]
    public void CardStoredUnderDifferentKey_IsInvalid()
    {
        var board = BoardSeed.Create();
        board.Cards["card-1"].Id = "card-other";

        Assert.Contains(BoardValidator.Validate(board, Limits), e => e.Contains("different id"));
    }

    [Fact]
    public void TooManyColumnsOrCards_IsInvalid()
    {
        var limits = new BoardLimitsOptions { MaxColumns = 4, MaxCards = 7 };

        var errors = BoardValidator.Validate(BoardSeed.Create(), limits);

        Assert.Contains(errors, e => e.Contains("columns; the limit is 4"));
        Assert.Contains(errors, e => e.Contains("cards; the limit is 7"));
    }

    [Fact]
    public void OverlongTextOrEmptyTitle_IsInvalid()
    {
        var board = BoardSeed.Create();
        board.Cards["card-1"].Title = new string('x', Limits.CardTitleMaxChars + 1);
        board.Cards["card-2"].Details = new string('x', Limits.CardDetailsMaxChars + 1);
        board.Cards["card-3"].Title = " ";
        board.Columns[0].Title = new string('x', Limits.ColumnTitleMaxChars + 1);

        var errors = BoardValidator.Validate(board, Limits);

        Assert.Contains(errors, e => e.Contains("'card-1' title is longer"));
        Assert.Contains(errors, e => e.Contains("'card-2' details is longer"));
        Assert.Contains(errors, e => e.Contains("'card-3' title is empty"));
        Assert.Contains(errors, e => e.Contains("title is longer than 100"));
    }

    [Fact]
    public void TextAtTheLimit_IsValid()
    {
        var board = BoardSeed.Create();
        board.Cards["card-1"].Title = new string('x', Limits.CardTitleMaxChars);
        board.Cards["card-1"].Details = new string('x', Limits.CardDetailsMaxChars);

        Assert.Empty(BoardValidator.Validate(board, Limits));
    }
}
