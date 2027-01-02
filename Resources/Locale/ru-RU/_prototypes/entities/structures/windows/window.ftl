ent-BaseWindowStructure = окно
    .desc = Смотри не заляпай.

ent-Window = { ent-BaseWindowStructure }
    .desc = { ent-BaseWindowStructure.desc }

ent-TintedWindow = тонированное окно
    .desc = { ent-BaseWindowStructure.desc }

ent-WindowRCDResistant = { ent-Window }
    .desc = { ent-Window.desc }

ent-BaseWindowStructureDirectional = направленное окно
    .desc = { ent-BaseWindowStructure.desc }

ent-WindowDirectional = { ent-BaseWindowStructureDirectional }
    .desc = { ent-BaseWindowStructureDirectional.desc }

ent-WindowDirectionalCorner = { ent-WindowDirectional }
    .suffix = Угол
    .desc = { ent-WindowDirectional.desc }

ent-WindowDirectionalRCDResistant = { ent-WindowDirectional }
    .desc = { ent-WindowDirectional.desc }

ent-WindowFrostedDirectional = направленное матовое окно
    .desc = { ent-BaseWindowStructureDirectional.desc }

ent-WindowFrostedDirectionalCorner = { ent-WindowFrostedDirectional }
    .suffix = Угол
    .desc = { ent-WindowFrostedDirectional.desc }

ent-WindowDiagonal = { ent-Window }
    .suffix = Диагональ
    .desc = { ent-Window.desc }
