using Bestiary.monsters;
using Cartographer.TextureSheet;
using ProjectMage.character;
using ProjectMage.character.def;
using ProjectMage.texturesheet;
using Skellingtons.character.def;

namespace SaS2Marksman;

public static class Extensions
{
    extension(Character character)
    {
        public MonsterDef GetMonsterDef()
        {
            return character.monsterIdx < 0 ? null : MonsterCatalog.monsterDef[character.monsterIdx];
        }

        public CharDef GetCharDef()
        {
            var def = character.GetMonsterDef();
            return def == null ? null : CharDefMgr.charDefList[def.gameMonster.defIdx];
        }

        public XTexture GetTexture()
        {
            var def = character.GetMonsterDef();
            return def == null ? null : Textures.tex[def.texIdx];
        }
    }
}