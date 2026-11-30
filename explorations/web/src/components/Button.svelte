<script>
  // A button used everywhere in the app.
  // label = the text, onclick = what happens on click
  let { label, onclick } = $props();
</script>

<button {onclick}>{label}</button>

<style>
  button {
    padding: 10px 16px;
    min-height: 44px;
    border: none;
    border-radius: 6px;
    background: #3b4cca;
    color: white;
    font-size: 16px;
    cursor: pointer;
  }

  button:hover {
    background: #2d3ba3;
  }
</style>
