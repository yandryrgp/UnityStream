using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityStream.Client
{
    /// <summary>Biblioteca de sprites personalizados y predefinidos generados en tiempo de ejecución.</summary>
    [CreateAssetMenu(fileName = "UnityStreamMiniMapSpriteLibrary", menuName = "UnityStream/MiniMapa/Sprite Library")]
    public sealed class UnityStreamMiniMapSpriteLibrary : ScriptableObject
    {
        public enum PredefinedIcon { Object, Player, Waypoint, Target, Poi, Destination, Vehicle, Building, Enemy, Ally, Camera, Spawn }
        [Serializable] public sealed class Entry { public string id; public Sprite sprite; }
        [SerializeField] private List<Entry> customSprites = new List<Entry>();
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        public Sprite GetSprite(string id)
        {
            var entry = customSprites.Find(x => x != null && x.id == id && x.sprite != null);
            return entry != null ? entry.sprite : GetPredefinedSprite(id);
        }

        public static Sprite GetPredefinedSprite(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) id = "object";
            if (Cache.TryGetValue(id, out var sprite)) return sprite;
            var pixels = new Color32[64 * 64];
            var bg = new Color32(13, 31, 49, 245);
            var white = new Color32(235, 245, 255, 255);
            var color = ColorFor(id);
            FillCircle(pixels, 32, 32, 29, bg);
            Ring(pixels, 32, 32, 28, 2, new Color32(105, 145, 177, 255));
            switch (id)
            {
                case "player": Polygon(pixels, new[] { new Vector2(32,56), new Vector2(12,13), new Vector2(32,23), new Vector2(52,13) }, color); break;
                case "waypoint": Polygon(pixels, new[] { new Vector2(32,5), new Vector2(53,27), new Vector2(32,58), new Vector2(11,27) }, color); FillCircle(pixels,32,29,9,white); FillCircle(pixels,32,29,5,bg); break;
                case "object": Polygon(pixels,new[] { new Vector2(32,7),new Vector2(55,21),new Vector2(55,43),new Vector2(32,57),new Vector2(9,43),new Vector2(9,21)},color); Line(pixels,32,8,32,56,2,white); Line(pixels,9,21,32,34,2,white); Line(pixels,55,21,32,34,2,white); break;
                case "target": Ring(pixels,32,32,23,4,color); Ring(pixels,32,32,11,3,white); FillCircle(pixels,32,32,4,color); Line(pixels,32,5,32,17,2,white); Line(pixels,32,47,32,59,2,white); Line(pixels,5,32,17,32,2,white); Line(pixels,47,32,59,32,2,white); break;
                case "poi": Polygon(pixels,Star(32,32,25,11,5),color); break;
                case "destination": Line(pixels,18,8,18,57,4,white); Polygon(pixels,new[] { new Vector2(21,10),new Vector2(53,18),new Vector2(39,32),new Vector2(21,27)},color); FillCircle(pixels,18,56,4,color); break;
                case "vehicle": Polygon(pixels,new[] { new Vector2(12,24),new Vector2(20,14),new Vector2(44,14),new Vector2(53,24),new Vector2(56,44),new Vector2(8,44)},color); FillCircle(pixels,18,45,5,white); FillCircle(pixels,46,45,5,white); break;
                case "building": Polygon(pixels,new[] { new Vector2(6,29),new Vector2(32,7),new Vector2(58,29),new Vector2(50,35),new Vector2(32,19),new Vector2(14,35)},color); Polygon(pixels,new[] { new Vector2(14,31),new Vector2(50,31),new Vector2(50,55),new Vector2(14,55)},white); Polygon(pixels,new[] { new Vector2(27,40),new Vector2(37,40),new Vector2(37,55),new Vector2(27,55)},bg); break;
                case "enemy": Polygon(pixels,new[] { new Vector2(32,7),new Vector2(57,54),new Vector2(7,54)},color); Line(pixels,32,22,32,39,4,white); FillCircle(pixels,32,47,2,white); break;
                case "ally": Polygon(pixels,new[] { new Vector2(32,6),new Vector2(55,15),new Vector2(50,43),new Vector2(32,58),new Vector2(14,43),new Vector2(9,15)},color); Line(pixels,19,32,29,42,4,white); Line(pixels,29,42,46,21,4,white); break;
                case "camera": Polygon(pixels,new[] { new Vector2(8,20),new Vector2(56,20),new Vector2(56,48),new Vector2(8,48)},color); Ring(pixels,32,34,12,4,white); FillCircle(pixels,32,34,5,bg); break;
                case "spawn": Ring(pixels,32,32,24,5,color); Line(pixels,32,17,32,47,5,white); Line(pixels,17,32,47,32,5,white); break;
                default: Polygon(pixels,new[] { new Vector2(32,7),new Vector2(56,32),new Vector2(32,57),new Vector2(8,32)},color); Ring(pixels,32,32,8,3,white); break;
            }
            var texture = new Texture2D(64,64,TextureFormat.RGBA32,false,true) { name="UnityStream_MiniMap_"+id, filterMode=FilterMode.Bilinear, wrapMode=TextureWrapMode.Clamp };
            texture.SetPixels32(pixels); texture.Apply(false,false);
            sprite = Sprite.Create(texture,new Rect(0,0,64,64),new Vector2(.5f,.5f),64f);
            sprite.name = "UnityStream_MiniMap_"+id; Cache[id]=sprite; return sprite;
        }

        private static Color32 ColorFor(string id)
        {
            switch(id) {
                case "player": return new Color32(53,177,255,255);
                case "waypoint": return new Color32(255,190,64,255);
                case "object": return new Color32(75,205,151,255);
                case "target": case "enemy": return new Color32(255,92,105,255);
                case "poi": return new Color32(185,135,255,255);
                case "destination": return new Color32(255,220,90,255);
                case "vehicle": return new Color32(75,190,225,255);
                case "building": return new Color32(190,205,220,255);
                case "ally": return new Color32(75,220,145,255);
                case "camera": return new Color32(110,175,255,255);
                case "spawn": return new Color32(255,145,70,255);
                default: return new Color32(170,195,215,255);
            }
        }
        private static void FillCircle(Color32[] p,int cx,int cy,int r,Color32 c) { for(int y=Math.Max(0,cy-r);y<=Math.Min(63,cy+r);y++) for(int x=Math.Max(0,cx-r);x<=Math.Min(63,cx+r);x++) if((x-cx)*(x-cx)+(y-cy)*(y-cy)<=r*r)p[y*64+x]=c; }
        private static void Ring(Color32[] p,int cx,int cy,int r,int t,Color32 c) { var outer=r*r;var inner=Math.Max(0,r-t)*(r-t);for(int y=Math.Max(0,cy-r);y<=Math.Min(63,cy+r);y++)for(int x=Math.Max(0,cx-r);x<=Math.Min(63,cx+r);x++){var d=(x-cx)*(x-cx)+(y-cy)*(y-cy);if(d<=outer&&d>=inner)p[y*64+x]=c;} }
        private static void Polygon(Color32[] p,Vector2[] pts,Color32 c) { for(int y=0;y<64;y++)for(int x=0;x<64;x++){bool inside=false;for(int i=0,j=pts.Length-1;i<pts.Length;j=i++){var a=pts[i];var b=pts[j];if(((a.y>y)!=(b.y>y))&&(x<(b.x-a.x)*(y-a.y)/(b.y-a.y)+a.x))inside=!inside;}if(inside)p[y*64+x]=c;} }
        private static void Line(Color32[] p,float x1,float y1,float x2,float y2,float t,Color32 c) { int minX=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(x1,x2)-t)),maxX=Mathf.Min(63,Mathf.CeilToInt(Mathf.Max(x1,x2)+t)),minY=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(y1,y2)-t)),maxY=Mathf.Min(63,Mathf.CeilToInt(Mathf.Max(y1,y2)+t));float dx=x2-x1,dy=y2-y1,len=dx*dx+dy*dy;for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++){float k=len<.001f?0:Mathf.Clamp01(((x-x1)*dx+(y-y1)*dy)/len),px=x1+k*dx,py=y1+k*dy;if((x-px)*(x-px)+(y-py)*(y-py)<=t*t)p[y*64+x]=c;} }
        private static Vector2[] Star(float cx,float cy,float outer,float inner,int count) { var pts=new Vector2[count*2];for(int i=0;i<pts.Length;i++){float a=Mathf.PI*.5f-i*Mathf.PI/count,r=i%2==0?outer:inner;pts[i]=new Vector2(cx+Mathf.Cos(a)*r,cy+Mathf.Sin(a)*r);}return pts; }
        public static string GetPredefinedGlyph(string id) { switch(id){case "player":return "▲";case "waypoint":return "●";case "object":return "◆";case "target":return "◎";case "poi":return "★";case "destination":return "⚑";case "vehicle":return "▰";case "building":return "⌂";case "enemy":return "▲";case "ally":return "◆";case "camera":return "◉";case "spawn":return "+";default:return "•";} }
    }
}
