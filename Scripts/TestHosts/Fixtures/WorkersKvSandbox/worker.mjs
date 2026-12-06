export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (request.method !== 'GET') return new Response(null, { status: 405 });
    if (request.headers.get('Authorization') !== 'Bearer ' + env.READER_TOKEN) {
      return new Response(null, { status: 401 });
    }

    const match = /^\/catalogue\/([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})$/.exec(url.pathname);
    if (!match || url.search || !JSON.parse(env.CATALOGUE_IDS).includes(match[1])) {
      return new Response(null, { status: 403 });
    }

    const record = await env.HOLONS.get('oasis-teaching/' + match[1], 'json');
    if (record === null) return new Response(null, { status: 404 });
    if (record.id !== match[1] || record.isPublic !== true || record.isDeleted === true) {
      return new Response(null, { status: 403 });
    }
    return Response.json(record, { headers: { 'Cache-Control': 'no-store' } });
  },
};
