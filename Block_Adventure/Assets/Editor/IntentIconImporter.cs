using UnityEditor;
using UnityEngine;

//--- 2026-07-23 Resources/IntentIcons/ 아래 PNG를 Sprite(Single)로 자동 임포트.
// 인텐트 아이콘은 Monster.cs가 Resources.Load<Sprite>로 부르므로 Sprite 타입이어야 함. 수동 설정 없이 넣기만 하면 됨.
public class IntentIconImporter : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/IntentIcons/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        //--- 플랫/벡터 아이콘이라 부드럽게(Bilinear). 픽셀아트 몹 스프라이트와 달리 Point 안 씀.
        ti.filterMode = FilterMode.Bilinear;
    }
}
