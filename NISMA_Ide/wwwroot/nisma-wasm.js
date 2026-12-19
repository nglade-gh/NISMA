// Chargement paresseux du compilateur WASM NISMA (mode statique seulement).
// Le service n'inclut jamais ce fichier ni _framework/ : il compile via /api/compile.
let programPromise = null;

async function loadProgram() {
  if (!programPromise) {
    programPromise = (async () => {
      const { dotnet } = await import('./_framework/dotnet.js');
      const runtime = await dotnet.create();
      const config = runtime.getConfig();
      const exports = await runtime.getAssemblyExports(config.mainAssemblyName);
      return exports.NISMA_Wasm.Program;
    })();
  }
  return programPromise;
}

window.nismaStaticCompile = async function (script) {
  const program = await loadProgram();
  return program.Compile(script);
};
