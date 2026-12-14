/* day-7/sql/00-seed.sql
   Practice data for the Day 7 SQL tasks (not app code).
   Runs only on QuotesDay7. Safe to re-run: it wipes and refills the practice tables. */

IF DB_NAME() <> N'QuotesDay7'
    THROW 50000, N'00-seed.sql runs only on QuotesDay7.', 1;

SET XACT_ABORT ON;   -- any error rolls back everything
SET NOCOUNT ON;

-- 1. Practice-only tables (not part of the EF model)
IF OBJECT_ID(N'dbo.Tags') IS NULL
    CREATE TABLE dbo.Tags (
        Id       int IDENTITY PRIMARY KEY,
        Name     nvarchar(50) NOT NULL,
        Category nvarchar(20) NOT NULL,
        CONSTRAINT UQ_Tags_Name_Category UNIQUE (Name, Category));

IF OBJECT_ID(N'dbo.QuoteTags') IS NULL
    CREATE TABLE dbo.QuoteTags (
        QuoteId int NOT NULL REFERENCES dbo.Quotes(Id),
        TagId   int NOT NULL REFERENCES dbo.Tags(Id),
        PRIMARY KEY (QuoteId, TagId));

BEGIN TRANSACTION;

-- 2. Wipe old practice data (child tables first, because of foreign keys)
DELETE FROM dbo.QuoteTags;
DELETE FROM dbo.Tags;
DELETE FROM dbo.CollectionItems;
DELETE FROM dbo.Collections;
DELETE FROM dbo.Quotes;

-- 3. Quotes: 10 authors, 35 quotes, fixed dates
INSERT INTO dbo.Quotes (Author, Text, CreatedAt, IsDeleted, OwnerId)
SELECT Author, Text, CreatedAt, IsDeleted, N'seed-day7'
FROM (VALUES
    -- EDGE: Twain has small and large gaps (2, 128, 1, 166 days)
    (N'Mark Twain', N'Courage is resistance to fear, mastery of fear, not absence of fear.', CAST('2025-01-10T09:15:00+05:30' AS datetimeoffset), 0),
    (N'Mark Twain', N'Always do right. This will gratify some people and astonish the rest.', '2025-01-12T18:40:00+05:30', 0),
    (N'Mark Twain', N'Few things are harder to put up with than the annoyance of a good example.', '2025-05-20T11:05:00+05:30', 0),
    (N'Mark Twain', N'Let us endeavor so to live that when we come to die even the undertaker will be sorry.', '2025-05-21T07:30:00+05:30', 0),
    (N'Mark Twain', N'Truth is stranger than fiction, but it is because Fiction is obliged to stick to possibilities; Truth isn''t.', '2025-11-03T21:00:00+05:30', 0),

    (N'Oscar Wilde', N'Experience is the name every one gives to their mistakes.', '2025-02-14T10:00:00+05:30', 0),
    (N'Oscar Wilde', N'I can resist everything except temptation.', '2025-08-01T16:20:00+05:30', 0),
    -- EDGE: Wilde's two latest quotes have the SAME CreatedAt (tie)
    (N'Oscar Wilde', N'We are all in the gutter, but some of us are looking at the stars.', '2026-03-15T10:00:00+05:30', 0),
    (N'Oscar Wilde', N'To love oneself is the beginning of a lifelong romance.', '2026-03-15T10:00:00+05:30', 0),

    (N'Jane Austen', N'There is no charm equal to tenderness of heart.', '2025-03-02T08:45:00+05:30', 0),
    (N'Jane Austen', N'I declare after all there is no enjoyment like reading!', '2025-09-18T19:10:00+05:30', 0),
    (N'Jane Austen', N'We have all a better guide in ourselves, if we would attend to it, than any other person can be.', '2026-06-07T12:00:00+05:30', 0),

    (N'Ralph Waldo Emerson', N'Trust thyself: every heart vibrates to that iron string.', '2025-01-25T06:30:00+05:30', 0),
    (N'Ralph Waldo Emerson', N'Nothing great was ever achieved without enthusiasm.', '2025-04-11T14:15:00+05:30', 0),
    (N'Ralph Waldo Emerson', N'The only way to have a friend is to be one.', '2025-12-24T20:00:00+05:30', 0),
    (N'Ralph Waldo Emerson', N'A foolish consistency is the hobgoblin of little minds.', '2026-09-09T09:09:00+05:30', 0),

    (N'Henry David Thoreau', N'The mass of men lead lives of quiet desperation.', '2025-03-21T05:50:00+05:30', 0),
    (N'Henry David Thoreau', N'Our life is frittered away by detail. Simplify, simplify.', '2025-03-23T05:55:00+05:30', 0),
    (N'Henry David Thoreau', N'I went to the woods because I wished to live deliberately.', '2025-10-30T17:25:00+05:30', 0),
    (N'Henry David Thoreau', N'If one advances confidently in the direction of his dreams, he will meet with a success unexpected in common hours.', '2026-07-04T11:11:00+05:30', 0),

    (N'Benjamin Franklin', N'Early to bed and early to rise, makes a man healthy, wealthy, and wise.', '2025-01-17T06:00:00+05:30', 0),
    (N'Benjamin Franklin', N'Well done is better than well said.', '2025-06-30T13:30:00+05:30', 0),
    (N'Benjamin Franklin', N'Lost time is never found again.', '2026-01-17T06:00:00+05:30', 0),
    -- EDGE: Franklin's NEWEST quote is soft-deleted
    (N'Benjamin Franklin', N'He that lives upon hope will die fasting.', '2026-10-05T22:45:00+05:30', 1),

    (N'Abraham Lincoln', N'A house divided against itself cannot stand.', '2025-06-16T15:00:00+05:30', 0),
    (N'Abraham Lincoln', N'We are not enemies, but friends. We must not be enemies.', '2026-03-04T12:30:00+05:30', 0),
    (N'Abraham Lincoln', N'With malice toward none, with charity for all.', '2026-11-19T10:45:00+05:30', 0),

    -- EDGE: Confucius and Seneca get NO tags (see step 5)
    (N'Confucius', N'Is it not pleasant to learn with a constant perseverance and application?', '2025-02-01T07:00:00+05:30', 0),
    (N'Confucius', N'Learning without thought is labour lost; thought without learning is perilous.', '2025-07-22T07:00:00+05:30', 0),
    (N'Confucius', N'When we see men of worth, we should think of equalling them.', '2026-04-28T07:00:00+05:30', 0),

    (N'Seneca', N'While we are postponing, life speeds by.', '2025-04-02T08:00:00+05:30', 0),
    (N'Seneca', N'We suffer more often in imagination than in reality.', '2025-10-12T08:00:00+05:30', 0),
    (N'Seneca', N'It is not that we have a short time to live, but that we waste a lot of it.', '2026-02-20T08:00:00+05:30', 0),
    (N'Seneca', N'Wherever there is a human being, there is an opportunity for a kindness.', '2026-08-15T08:00:00+05:30', 0),

    -- EDGE: Dickinson has exactly ONE quote
    (N'Emily Dickinson', N'Hope is the thing with feathers that perches in the soul.', '2026-05-12T18:30:00+05:30', 0)
) AS v(Author, Text, CreatedAt, IsDeleted);

-- 4. Tags. EDGE: 'hope' and 'love' exist in BOTH categories
INSERT INTO dbo.Tags (Name, Category) VALUES
    (N'hope', N'theme'), (N'love', N'theme'), (N'hope', N'mood'), (N'love', N'mood'),
    (N'courage', N'theme'), (N'wisdom', N'theme'), (N'time', N'theme'), (N'friendship', N'theme'),
    (N'learning', N'theme'), (N'nature', N'theme'), (N'humor', N'theme'), (N'politics', N'theme'),
    (N'playful', N'mood'), (N'reflective', N'mood'), (N'inspiring', N'mood'), (N'melancholy', N'mood');

-- 5. Tag links, matched by author + the first words of the quote
INSERT INTO dbo.QuoteTags (QuoteId, TagId)
SELECT q.Id, t.Id
FROM (VALUES
    (N'Mark Twain', N'Courage', N'courage', N'theme'), (N'Mark Twain', N'Courage', N'inspiring', N'mood'),
    (N'Mark Twain', N'Always', N'humor', N'theme'),    (N'Mark Twain', N'Always', N'playful', N'mood'),
    (N'Mark Twain', N'Few', N'humor', N'theme'),
    (N'Mark Twain', N'Let us', N'humor', N'theme'),    (N'Mark Twain', N'Let us', N'reflective', N'mood'),
    (N'Mark Twain', N'Truth', N'wisdom', N'theme'),

    (N'Oscar Wilde', N'Experience', N'wisdom', N'theme'), (N'Oscar Wilde', N'Experience', N'playful', N'mood'),
    (N'Oscar Wilde', N'I can', N'humor', N'theme'),
    (N'Oscar Wilde', N'We are all', N'hope', N'theme'),   (N'Oscar Wilde', N'We are all', N'hope', N'mood'),
    (N'Oscar Wilde', N'To love', N'love', N'theme'),      (N'Oscar Wilde', N'To love', N'playful', N'mood'),

    (N'Jane Austen', N'There is', N'love', N'theme'),  (N'Jane Austen', N'There is', N'love', N'mood'),
    (N'Jane Austen', N'I declare', N'learning', N'theme'),
    (N'Jane Austen', N'We have', N'wisdom', N'theme'), (N'Jane Austen', N'We have', N'reflective', N'mood'),

    (N'Ralph Waldo Emerson', N'Trust', N'courage', N'theme'),     (N'Ralph Waldo Emerson', N'Trust', N'inspiring', N'mood'),
    (N'Ralph Waldo Emerson', N'Nothing', N'inspiring', N'mood'),
    (N'Ralph Waldo Emerson', N'The only', N'friendship', N'theme'), (N'Ralph Waldo Emerson', N'The only', N'love', N'mood'),
    (N'Ralph Waldo Emerson', N'A foolish', N'wisdom', N'theme'),

    (N'Henry David Thoreau', N'The mass', N'melancholy', N'mood'),
    (N'Henry David Thoreau', N'Our life', N'time', N'theme'), (N'Henry David Thoreau', N'Our life', N'reflective', N'mood'),
    (N'Henry David Thoreau', N'I went', N'nature', N'theme'),
    (N'Henry David Thoreau', N'If one', N'hope', N'theme'),   (N'Henry David Thoreau', N'If one', N'inspiring', N'mood'),

    (N'Benjamin Franklin', N'Early', N'wisdom', N'theme'),
    (N'Benjamin Franklin', N'Well done', N'wisdom', N'theme'),
    (N'Benjamin Franklin', N'Lost', N'time', N'theme'),       (N'Benjamin Franklin', N'Lost', N'melancholy', N'mood'),
    (N'Benjamin Franklin', N'He that', N'hope', N'theme'),    -- tag on the deleted quote

    (N'Abraham Lincoln', N'A house', N'politics', N'theme'),
    (N'Abraham Lincoln', N'We are not', N'friendship', N'theme'), (N'Abraham Lincoln', N'We are not', N'hope', N'mood'),
    (N'Abraham Lincoln', N'With malice', N'politics', N'theme'),  (N'Abraham Lincoln', N'With malice', N'love', N'theme'),

    (N'Emily Dickinson', N'Hope', N'hope', N'theme'), (N'Emily Dickinson', N'Hope', N'hope', N'mood')
) AS x(Author, TextStart, Tag, Category)
JOIN dbo.Quotes q ON q.Author = x.Author AND q.Text LIKE x.TextStart + N'%'
JOIN dbo.Tags   t ON t.Name = x.Tag AND t.Category = x.Category;

-- 44 = rows in the list above; catches typos and prefixes that match 0 or 2+ quotes
IF @@ROWCOUNT <> 44
    THROW 50001, N'QuoteTags: expected 44 links. Check author names and quote prefixes.', 1;

-- 6. Sets. classic only: Austen, Seneca. modern only: Wilde, Dickinson.
--    both: Twain, Emerson, Thoreau. neither: Franklin, Lincoln, Confucius.
INSERT INTO dbo.Collections (Name, OwnerId) VALUES (N'classic', N'seed-day7'), (N'modern', N'seed-day7');

INSERT INTO dbo.CollectionItems (CollectionId, QuoteId, AddedAt)
SELECT c.Id, q.Id, CONVERT(datetime2, q.CreatedAt)
FROM (VALUES
    (N'classic', N'Jane Austen'), (N'classic', N'Seneca'),
    (N'modern', N'Oscar Wilde'),  (N'modern', N'Emily Dickinson'),
    (N'classic', N'Mark Twain'),          (N'modern', N'Mark Twain'),
    (N'classic', N'Ralph Waldo Emerson'), (N'modern', N'Ralph Waldo Emerson'),
    (N'classic', N'Henry David Thoreau'), (N'modern', N'Henry David Thoreau')
) AS m(CollectionName, Author)
JOIN dbo.Collections c ON c.Name = m.CollectionName
JOIN dbo.Quotes      q ON q.Author = m.Author;

COMMIT;

-- 7. Summary: expect 35 / 10 / 16 / 44 / 38
SELECT (SELECT COUNT(*) FROM dbo.Quotes)                 AS Quotes,
       (SELECT COUNT(DISTINCT Author) FROM dbo.Quotes)   AS Authors,
       (SELECT COUNT(*) FROM dbo.Tags)                   AS Tags,
       (SELECT COUNT(*) FROM dbo.QuoteTags)              AS QuoteTags,
       (SELECT COUNT(*) FROM dbo.CollectionItems)        AS CollectionItems;