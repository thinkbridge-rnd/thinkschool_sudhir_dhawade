WITH counts AS (
    select q.Author,  count(*) as QuoteCount
    from Quotes q
    where IsDeleted = 0
    group by q.Author
),
latest AS (
    select q.Author, q.Text, q.CreatedAt, 
    ROW_NUMBER() OVER (PARTITION BY q.Author 
                        ORDER BY q.CreatedAt DESC, q.Id DESC) as rn
    from Quotes q
    where IsDeleted = 0
)       

select c.Author, c.QuoteCount, l.Text
from counts c 
join latest l on c.Author = l.Author
where l.rn = 1
order by c.QuoteCount DESC, c.Author;
