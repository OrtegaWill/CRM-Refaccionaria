import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { configurar, limpiar } from '../../../pruebas/aplicacion';
import { ContrasenaTemporal, DatosDeTemporal, SecretoDeUnaVez } from './contrasena-temporal';

describe('ContrasenaTemporal: cajita de un solo uso (IT-016, criterio 3; DEC-085)', () => {
  afterEach(limpiar);

  async function abrir(secreto: SecretoDeUnaVez) {
    configurar();
    const ref = TestBed.inject(SuperposicionServicio).abrirDialogo<void, DatosDeTemporal>(
      ContrasenaTemporal,
      { titulo: 'Contraseña temporal', datos: { acceso: 'dora', venceEn: null, secreto } },
    );
    await new Promise((r) => setTimeout(r));
    return ref;
  }

  it('BR-CORE-006: al abrirse toma la contraseña y deja la cajita en null; la muestra una vez', async () => {
    const secreto: SecretoDeUnaVez = { valor: 'Zx9kLm2Q' };
    await abrir(secreto);
    expect(secreto.valor).toBeNull();
    expect(document.querySelector('[data-temporal]')?.textContent).toBe('Zx9kLm2Q');
  });

  it('BR-CORE-006: al cerrarse se vacía y no queda en la pantalla', async () => {
    const secreto: SecretoDeUnaVez = { valor: 'Zx9kLm2Q' };
    const ref = await abrir(secreto);
    ref.cerrar();
    await new Promise((r) => setTimeout(r));
    expect(document.querySelector('[data-temporal]')).toBeNull();
    expect(secreto.valor).toBeNull();
  });
});
