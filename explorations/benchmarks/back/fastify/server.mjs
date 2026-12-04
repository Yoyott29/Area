import Fastify from 'fastify';
const app = Fastify({ logger: false });
app.get('/json', async () => ({ message: 'Hello, World!' }));
await app.listen({ port: 5102, host: '127.0.0.1' });
