using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Owns only its event-spawned enemies. Generation and kill notification prevent pooled reuse from being mistaken for a live boss.</summary>
internal sealed class TarotEnemyGroup
{
    private sealed class Entry
    {
        internal readonly HordeEnemy Enemy;
        internal readonly uint Generation;
        internal bool Killed;
        internal Entry(HordeEnemy enemy){Enemy=enemy;Generation=enemy.SpawnGeneration;enemy.KilledAtPosition+=OnKilled;}
        internal bool Alive=>Enemy!=null && Enemy.SpawnGeneration==Generation && Enemy.gameObject.activeInHierarchy && !Enemy.IsDead;
        private void OnKilled(HordeEnemy enemy,Vector3 position){if(enemy.SpawnGeneration==Generation)Killed=true;}
        internal void Detach(){if(Enemy!=null)Enemy.KilledAtPosition-=OnKilled;}
    }
    private readonly List<Entry> entries=new List<Entry>(8);
    private readonly HordeManager horde;
    public int Killed {get;private set;}
    public int Lost {get;private set;}
    public int Count=>entries.Count;
    public TarotEnemyGroup(HordeManager horde){this.horde=horde;}
    public bool TrySpawn(HordeEnemy prefab,float health,float speed,float damage,float motion,float scale=1f)
    {
        if(horde==null)return false;
        HordeEnemy enemy=horde.TrySpawnTarotEnemy(prefab,health,speed,damage,motion,scale);
        if(enemy==null)return false;
        entries.Add(new Entry(enemy));return true;
    }
    public void Prune()
    {
        for(int i=entries.Count-1;i>=0;i--)
        {
            var entry=entries[i];if(entry.Alive)continue;
            if(entry.Killed)Killed++;else Lost++;
            entry.Detach();entries.RemoveAt(i);
        }
    }
    // Only recurring pursuit groups opt into this; never use for bosses or failed trials.
    public bool RetireIfAllDistant(Vector3 anchor,float minDistance)
    {
        if(entries.Count==0)return true;
        float sqr=Mathf.Max(1f,minDistance);sqr*=sqr;
        foreach(var entry in entries)
        {
            if(!entry.Alive)continue;
            Vector3 delta=entry.Enemy.transform.position-anchor;delta.y=0f;
            if(delta.sqrMagnitude<sqr)return false;
        }
        // Pool reclamation is deliberately NOT a kill, so no reward or judgement credit.
        End();return true;
    }
    public void End()
    {
        for(int i=entries.Count-1;i>=0;i--)
        {
            var entry=entries[i];entry.Detach();
            if(entry.Alive && horde!=null)horde.DespawnEnemy(entry.Enemy);
        }
        entries.Clear();
    }
}
