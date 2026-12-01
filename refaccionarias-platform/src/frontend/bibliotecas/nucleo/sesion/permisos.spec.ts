import { describe, expect, it } from 'vitest';
import { seccionVisible, tienePermiso } from './permisos';

const p = (...codigos: string[]) => codigos.map((permiso) => ({ permiso, limite: null }));

describe('Permisos del menú (IT-014; IT-020)', () => {
  it('un prefijo coincide con el inicio del permiso', () => {
    expect(seccionVisible(p('core.usuario.administrar'), 'core.')).toBe(true);
    expect(seccionVisible(p('xcore.usuario'), 'core.')).toBe(false);
  });

  it('IT-020: un prefijo con * es un sufijo (los permisos de autorizar de cualquier módulo)', () => {
    expect(seccionVisible(p('ven.descuento.autorizar'), ['core.', '*.autorizar'])).toBe(true);
    expect(seccionVisible(p('inv.ajuste.autorizar'), '*.autorizar')).toBe(true);
    expect(seccionVisible(p('ven.descuento.autorizarmal'), '*.autorizar')).toBe(false);
    expect(seccionVisible(p('ven.venta.crear'), '*.autorizar')).toBe(false);
  });

  it('sin prefijo no se ve nada y tienePermiso es exacto', () => {
    expect(seccionVisible(p('core.x'), undefined)).toBe(false);
    expect(tienePermiso(p('core.bitacora.consultar'), 'core.bitacora.consultar')).toBe(true);
    expect(tienePermiso(p('core.bitacora.consultar'), 'core.bitacora')).toBe(false);
  });
});
