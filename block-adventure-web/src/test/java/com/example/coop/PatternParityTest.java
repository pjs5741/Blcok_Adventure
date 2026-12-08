package com.example.coop;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.ValueSource;
import static org.assertj.core.api.Assertions.assertThat;

class PatternParityTest {
    final ObjectMapper json = new ObjectMapper();
    Room room;
    TestPlayer host, guest;
    @BeforeEach void setup() throws Exception {
        host = new TestPlayer("h"); guest = new TestPlayer("g");
        room = new Room("test", host.session, "h", new WebSocketMessenger(json));
        room.addGuest(guest.session,"g");
        room.setReady(host.session,true); room.setReady(guest.session,true);
        room.startByHost(host.session); room.onNodeDone(host.session); room.onNodeDone(guest.session);
    }
    void start(String intent) {
        start(intent, 1);
    }
    void start(String intent, int attackInterval) {
        var m=json.createObjectNode().put("nodeId",1).put("monsterHp",1000).put("attackInterval",attackInterval);
        m.putArray("intentPool").add(intent);
        room.onMapSelect(host.session,m);
    }
    ObjectNode turn(int n) { return json.createObjectNode().put("nodeId",1).put("turnId",n).put("damage",0); }
    ObjectNode board(int turn,int width,int height) {
        var b=json.createObjectNode().put("nodeId",1).put("turnId",turn).put("gridWidth",width).put("gridHeight",height);
        var a=b.putArray("grid"); for(int i=0;i<width*height;i++) a.add(i==width*height-1?4:0);
        return b;
    }
    void ready(ObjectNode h,ObjectNode g) { room.onTurnReady(host.session,h); room.onTurnReady(guest.session,g); }
    @ParameterizedTest @ValueSource(strings={"RowAttack","ConvertBlocks","Blind","GravityShift","GravityShiftRight","Pivot","SelfCleanse","Dispel","Freeze","TimeBomb","Devour"})
    void everySoloPatternReachesBothPlayersWithSameSeed(String intent) {
        start(intent); ready(turn(1),turn(1));
        var h=host.messages("resolve").get(0); var g=guest.messages("resolve").get(0);
        assertThat(h.path("intent").asText()).isEqualTo(intent);
        assertThat(g.path("intent")).isEqualTo(h.path("intent"));
        assertThat(g.path("intentSeed")).isEqualTo(h.path("intentSeed"));
        assertThat(g.path("nextIntentSeed")).isEqualTo(h.path("nextIntentSeed"));
    }
    @Test void rotationDimensionsAndCompletionBarrierFollowBothPlayers() {
        start("Pivot"); ready(turn(1),turn(1));
        room.onPatternDone(host.session,board(1,21,11));
        room.onTurnReady(host.session,turn(2));
        assertThat(host.messages("turnRejected")).hasSize(1);
        assertThat(host.messages("patternComplete")).isEmpty();
        room.onPatternDone(guest.session,board(1,21,11));
        assertThat(host.messages("patternComplete").get(0).path("partnerGridWidth").asInt()).isEqualTo(21);
        room.onPatternDone(guest.session,board(1,11,21));
        assertThat(host.messages("patternComplete")).hasSize(1);
        room.onGrid(guest.session,board(2,11,21));
        assertThat(host.messages("grid").get(0).path("partnerGridHeight").asInt()).isEqualTo(21);
        ready(turn(2),turn(2)); assertThat(host.messages("resolve")).hasSize(2);
    }
    @Test void shieldsSpendWholeGroupsForBothPlayersBeforeAttackIsDue() {
        start("Pivot", 3); ready(turn(1).put("shieldStacks",9),turn(1).put("shieldStacks",23));
        var h=host.messages("resolve").get(0); var g=guest.messages("resolve").get(0);
        assertThat(h.path("intent").asText()).isEqualTo("None");
        assertThat(h.path("nextIntent").asText()).isEqualTo("Pivot");
        assertThat(h.path("shieldSpent").asInt()).isZero();
        assertThat(h.path("partnerShieldSpent").asInt()).isEqualTo(20);
        assertThat(g.path("shieldSpent").asInt()).isEqualTo(20);
        assertThat(h.path("attackCountdown").asInt()).isEqualTo(4);
        room.onPatternDone(host.session,board(1,11,21)); room.onPatternDone(guest.session,board(1,11,21));
        ready(turn(2).put("shieldStacks",10),turn(2).put("shieldStacks",13));
        assertThat(host.messages("resolve").get(1).path("attackCountdown").asInt()).isEqualTo(5);
        assertThat(host.messages("resolve").get(1).path("shieldSpent").asInt()).isEqualTo(10);
        assertThat(host.messages("resolve").get(1).path("partnerShieldSpent").asInt()).isEqualTo(10);
    }
    @Test void guardianDelayStacksWithShieldDelay() {
        start("RowAttack"); ready(turn(1).put("attackDelay",1).put("shieldStacks",10),turn(1));
        var r=host.messages("resolve").get(0);
        assertThat(r.path("intent").asText()).isEqualTo("None");
        assertThat(r.path("shieldSpent").asInt()).isEqualTo(10);
        assertThat(r.path("attackCountdown").asInt()).isEqualTo(2);
    }
    @Test void devourGrowthUsesBothBoardsExactlyOnce() {
        start("Devour"); ready(turn(1),turn(1));
        room.onPatternDone(host.session,board(1,11,21).put("devouredBlocks",2));
        room.onPatternDone(host.session,board(1,11,21).put("devouredBlocks",99));
        room.onPatternDone(guest.session,board(1,11,21).put("devouredBlocks",5));
        assertThat(host.messages("patternComplete").get(0).path("devouredBlocks").asInt()).isEqualTo(7);
        assertThat(guest.messages("patternComplete").get(0).path("devouredBlocks").asInt()).isEqualTo(7);
    }
    @Test void poisonCanEndTheBattleBeforeTheMonsterActs() {
        start("RowAttack");
        ready(turn(1).put("damage", 900).put("poisonDamage", 60), turn(1).put("poisonDamage", 40));
        var result = host.messages("resolve").get(0);
        assertThat(result.path("ownDamage").asInt()).isEqualTo(900);
        assertThat(result.path("ownPoisonDamage").asInt()).isEqualTo(60);
        assertThat(result.path("partnerPoisonDamage").asInt()).isEqualTo(40);
        assertThat(result.path("monsterDead").asBoolean()).isTrue();
        assertThat(result.path("intent").asText()).isEqualTo("None");
    }
    @Test void burnWaitsForBothPlayersAfterTheMonsterActsAndCanEndCombat() {
        start("RowAttack");
        ready(turn(1).put("damage", 900), turn(1));
        assertThat(host.messages("resolve").get(0).path("intent").asText()).isEqualTo("RowAttack");
        room.onPatternDone(host.session, board(1, 11, 21).put("burnDamage", 40));
        room.onPatternDone(host.session, board(1, 11, 21).put("burnDamage", 999));
        assertThat(host.messages("patternComplete")).isEmpty();
        room.onPatternDone(guest.session, board(1, 11, 21).put("burnDamage", 60));
        var result = host.messages("patternComplete").get(0);
        assertThat(result.path("ownBurnDamage").asInt()).isEqualTo(40);
        assertThat(result.path("partnerBurnDamage").asInt()).isEqualTo(60);
        assertThat(result.path("monsterHp").asInt()).isZero();
        assertThat(guest.messages("patternComplete").get(0).path("monsterDead").asBoolean()).isTrue();
        assertThat(host.messages("battleEnd")).hasSize(1);
    }
    @Test void cleanseRemovesBurnAfterPoisonHasAlreadyHit() {
        start("SelfCleanse");
        ready(turn(1).put("poisonDamage", 15), turn(1));
        assertThat(host.messages("resolve").get(0).path("monsterHp").asInt()).isEqualTo(985);
        room.onPatternDone(host.session, board(1, 11, 21).put("burnDamage", 30));
        room.onPatternDone(guest.session, board(1, 11, 21).put("burnDamage", 60));
        var result = host.messages("patternComplete").get(0);
        assertThat(result.path("monsterHp").asInt()).isEqualTo(985);
        assertThat(result.path("ownBurnDamage").asInt()).isZero();
        assertThat(result.path("partnerBurnDamage").asInt()).isZero();
    }
    @Test void oldBattleAndInvalidBoardCannotOverwritePreviewOrResolve() {
        start("Pivot");
        room.onGrid(host.session,board(1,21,11).put("nodeId",99));
        room.onGrid(host.session,board(1,21,11).put("gridWidth",1));
        room.onTurnReady(host.session,turn(1).put("nodeId",99)); room.onTurnReady(guest.session,turn(1));
        assertThat(guest.messages("grid")).isEmpty(); assertThat(guest.messages("resolve")).isEmpty();
        room.onTurnReady(host.session,turn(1)); assertThat(guest.messages("resolve")).hasSize(1);
    }
}
