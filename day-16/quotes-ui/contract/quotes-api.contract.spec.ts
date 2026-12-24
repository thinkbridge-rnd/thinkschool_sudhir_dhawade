import { describe, expect, it } from 'vitest';

// Calls the real API, so it must be running. Run with: npm run test:contract
const QUOTES_URL = 'http://localhost:5290/api/quotes';

describe('GET /api/quotes contract', () => {
  it('returns 200 with a page of quotes', async () => {
    const response = await fetch(`${QUOTES_URL}?page=1&size=5`);
    expect(response.status).toBe(200);

    const body = await response.json();
    expect(body).toMatchObject({
      page: 1,
      size: 5,
      totalCount: expect.any(Number),
      items: expect.any(Array),
    });

    // An empty list would make the item checks below pass without checking anything.
    expect(body.items.length).toBeGreaterThan(0);
    expect(body.items.length).toBeLessThanOrEqual(5);

    for (const item of body.items) {
      expect(item).toMatchObject({
        id: expect.any(Number),
        text: expect.any(String),
        author: expect.any(String),
        createdAt: expect.any(String),
      });
      expect(Date.parse(item.createdAt)).not.toBeNaN();
    }
  });

  it('returns 400 ValidationProblemDetails when size is 0', async () => {
    const response = await fetch(`${QUOTES_URL}?page=1&size=0`);
    expect(response.status).toBe(400);
    expect(response.headers.get('content-type')).toContain('application/problem+json');

    const body = await response.json();
    expect(body).toMatchObject({
      status: 400,
      title: expect.any(String),
      errors: { size: ['Size must be between 1 and 100.'] },
    });
  });
});
