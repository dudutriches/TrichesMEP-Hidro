import js from '@eslint/js';
import globals from 'globals';

export default [
  {
    ...js.configs.recommended,
    files: ['src/TrichesMEP.Hidro/ui/**/*.mjs', 'tests/ui/**/*.mjs'],
    languageOptions: { globals: globals.browser }
  },
  {
    files: ['tests/ui/**/*.mjs'],
    languageOptions: { globals: globals.nodeBuiltin }
  }
];
