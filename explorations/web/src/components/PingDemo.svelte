<script>
  import Button from './Button.svelte';

  // Server URL: VITE_API_URL at build time, otherwise localhost:8080
  const apiUrl = import.meta.env.VITE_API_URL || 'http://localhost:8080';

  let count = $state(null);
  let error = $state('');
  let loading = $state(false);

  async function ping() {
    loading = true;
    error = '';
    try {
      const res = await fetch(`${apiUrl}/api/clicks`, { method: 'POST' });
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      count = (await res.json()).count;
    } catch (e) {
      error = `Serveur injoignable (${apiUrl}) : ${e.message}`;
    } finally {
      loading = false;
    }
  }
</script>

<section>
  <h3>Demo : client - serveur - base de donnees</h3>
  <Button label={loading ? '...' : 'Ping server / +1 click'} onclick={ping} />
  {#if count !== null}
    <p>Clicks en base : <strong>{count}</strong></p>
  {/if}
  {#if error}
    <p class="error">{error}</p>
  {/if}
</section>

<style>
  section {
    margin-top: 24px;
    padding-top: 16px;
    border-top: 1px solid #ccc;
  }
  .error {
    color: #b00020;
  }
</style>
