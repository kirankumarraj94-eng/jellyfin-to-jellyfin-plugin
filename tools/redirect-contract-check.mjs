// Loopback-only transport proof. The upstream uses synthetic credentials and media.
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { once } from 'node:events';

async function listen(handler) {
    const server = createServer(handler);
    server.listen(0, '127.0.0.1');
    await once(server, 'listening');
    return { server, origin: `http://127.0.0.1:${server.address().port}` };
}

const upstreamRequests = [];
const upstream = await listen((request, response) => {
    const url = new URL(request.url, 'http://fixture.invalid');
    upstreamRequests.push({ path: url.pathname, authorization: request.headers.authorization, range: request.headers.range });

    if (url.searchParams.get('ApiKey') !== 'fixture-token') {
        response.writeHead(401).end();
    } else if (url.pathname === '/master.m3u8') {
        response.writeHead(200, { 'Content-Type': 'application/vnd.apple.mpegurl' })
            .end('#EXTM3U\nsegment.ts\n');
    } else if (request.headers.range) {
        response.writeHead(206, { 'Content-Range': 'bytes 0-3/12', 'Accept-Ranges': 'bytes' }).end('mock');
    } else {
        response.writeHead(200).end('mock segment');
    }
});

let centralRequests = 0;
const central = await listen((request, response) => {
    centralRequests++;
    if (request.headers.authorization !== 'Bearer central-fixture') {
        response.writeHead(403).end();
        return;
    }

    response.writeHead(307, { Location: `${upstream.origin}/video`, 'Content-Length': '0' }).end();
});

try {
    const options = { headers: { Authorization: 'Bearer central-fixture', Range: 'bytes=0-3' } };
    const denied = await fetch(`${central.origin}/redirect`);
    assert.equal(denied.status, 403);
    assert.equal(upstreamRequests.length, 0);

    const manual = await fetch(`${central.origin}/redirect`, { ...options, redirect: 'manual' });
    assert.equal(manual.status, 307);
    assert.equal(await manual.text(), '');
    assert.equal(upstreamRequests.length, 0);

    const redirected = await fetch(`${central.origin}/redirect`, options);
    assert.equal(redirected.status, 401);
    assert.equal(redirected.url, `${upstream.origin}/video`);
    assert.deepEqual(upstreamRequests[0], { path: '/video', authorization: undefined, range: 'bytes=0-3' });
    assert.equal(centralRequests, 3);

    // Demonstrate what self-authorized media and relative segment resolution require.
    const direct = await fetch(`${upstream.origin}/video?ApiKey=fixture-token`, { headers: { Range: 'bytes=0-3' } });
    assert.equal(direct.status, 206);
    assert.equal(await direct.text(), 'mock');

    const master = await fetch(`${upstream.origin}/master.m3u8?ApiKey=fixture-token`);
    const segment = new URL((await master.text()).trim().split('\n')[1], master.url);
    assert.equal(segment.search, '');
    assert.equal((await fetch(segment)).status, 401);
    assert.equal(centralRequests, 3);

    console.log('Redirect fixture passed: empty 307, cross-origin auth stripped, Range retained, segment query not inherited.');
} finally {
    for (const { server } of [central, upstream]) {
        server.close();
        server.closeAllConnections();
    }
}
