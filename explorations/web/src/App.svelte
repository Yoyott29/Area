<script>
  import Button from './components/Button.svelte';
  import PingDemo from './components/PingDemo.svelte';
  import ServiceCard from './components/ServiceCard.svelte';

  // the page we are showing: 'home' or 'services'
  let page = $state('home');

  // the list of services (just fake data for now)
  let services = $state([
    { name: 'Gmail', connected: true },
    { name: 'Discord', connected: false },
    { name: 'GitHub', connected: false }
  ]);

  function toggleService(service) {
    service.connected = !service.connected;
  }
</script>

<header>
  <h1>AREA</h1>
  <Button label="Accueil" onclick={() => (page = 'home')} />
  <Button label="Services" onclick={() => (page = 'services')} />
</header>

<main>
  {#if page === 'home'}
    <h2>Bienvenue sur AREA</h2>
    <p>Quand quelque chose se passe dans un service, AREA fait quelque chose dans un autre.</p>
    <PingDemo />
  {:else}
    <h2>Mes services</h2>
    {#each services as service}
      <ServiceCard
        name={service.name}
        connected={service.connected}
        ontoggle={() => toggleService(service)}
      />
    {/each}
  {/if}
</main>

<style>
  header {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 12px 20px;
    background: #14161b;
    color: white;
  }

  header h1 {
    margin: 0;
    margin-right: auto;
    font-size: 24px;
  }

  main {
    max-width: 600px;
    margin: 0 auto;
    padding: 20px;
  }
</style>
