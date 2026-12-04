<script>
  import Button from './Button.svelte';

  // name = service name, connected = true or false
  let { name, connected, ontoggle } = $props();
</script>

<div class="card">
  <h2>{name}</h2>
  <p>{connected ? 'Connecté' : 'Non connecté'}</p>
  <Button label={connected ? 'Déconnecter' : 'Connecter'} onclick={ontoggle} />
</div>

<style>
  .card {
    background: white;
    border: 1px solid #ccc;
    border-radius: 8px;
    padding: 16px;
    margin-bottom: 12px;
  }

  h2 {
    margin: 0 0 8px 0;
    font-size: 20px;
  }
</style>
