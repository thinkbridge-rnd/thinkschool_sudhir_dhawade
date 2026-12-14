
-- AUTHORS WITH QUOTES THAT HAVE NO TAGS
select  Author
from Quotes
where IsDeleted = 0

EXCEPT

select  q.Author
from Quotes q
join QuoteTags qt
on q.Id = qt.QuoteId
where q.IsDeleted = 0;




-- AUTHORS IN BOTH MODERN AND CLASSIC SETS
-- There is no set table for authors, so I created two collections: 'modern' and 'classic' and used it to write a query to find authors in both sets
select q.Author
from Quotes q
join CollectionItems ci on q.Id = ci.QuoteId
join Collections c on ci.CollectionId = c.Id
where q.IsDeleted = 0 and
c.Name = 'modern'

INTERSECT

select q.Author
from Quotes q
join CollectionItems ci on q.Id = ci.QuoteId
join Collections c on ci.CollectionId = c.Id
where q.IsDeleted = 0 and
c.Name = 'classic';


--combined two disticnt tag categories: 'theme' and 'mood'
select t.Name
from Tags t
where t.Category = 'theme'

UNION

select t.Name
from Tags t
where t.Category = 'mood';  