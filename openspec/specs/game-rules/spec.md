# Game Rules Specification

## Purpose

Define the rules of an unnamed four-player territory game inspired by Chinese Checkers, Rock Paper Scissors, and the Game of Life, suitable for modelling on a computer.

This specification covers setup, ownership, legal placement, captures, turns, and victory. Inspiration does not import additional rules: movement, jumping, and automatic Game of Life updates are not specified.

## Definitions

- **Square:** One of the board's 64 cells.
- **Intersection:** One of the board's 81 grid-line intersections, where tokens are placed.
- **Bordering square:** A square having a specified intersection as one of its four corners. An intersection has one, two, or four bordering squares.
- **Flag square:** The single square touching a player's flag at an outer corner of the board.
- **Reserve:** A player's regular tokens not currently on the board.
- **Resolved position:** The board after a placement and all resulting captures have completed.
- **Territory score:** The number of squares currently owned by a player.

For examples, intersections use coordinates `(x, y)` with both coordinates from 0 to 8. Square `(x, y)`, with both coordinates from 0 to 7, has corners `(x, y)`, `(x+1, y)`, `(x, y+1)`, and `(x+1, y+1)`. These coordinates are notation, not a required implementation.

## Requirements

### Requirement: Board and player setup

The game SHALL have exactly four players, each with a distinct colour and a different outer corner of an 8-by-8-square board. The board SHALL have 9-by-9 playable intersections. Each intersection SHALL hold at most one token.

#### Scenario: New board
- WHEN a game is created
- THEN it has 64 squares and 81 intersections
- AND the four players are assigned different corners

### Requirement: Token inventory and flags

Each player SHALL have one strength-zero flag permanently occupying their assigned outer corner and ten regular three-sided die tokens initially in reserve. Regular tokens SHALL have a chosen value of 1, 2, or 3 while on the board. Flags SHALL NOT be moved, removed, or returned to reserve.

#### Scenario: Initial inventory
- WHEN setup is complete
- THEN the board contains exactly four flags and no regular tokens
- AND every player has ten regular tokens in reserve
- AND each player's flag square is owned by that player

### Requirement: Starting player and turn order

The game SHALL randomly select one of the four players to take the first turn. Turns SHALL then proceed clockwise around the board, including turns on which a player must pass.

#### Scenario: Clockwise progression
- GIVEN the northwest player takes the first turn
- WHEN four turns complete without ending the game
- THEN the players have acted in northwest, northeast, southeast, southwest order
- AND the northwest player is next

### Requirement: Cyclic token strength

Token strength SHALL use the following relationships, not numeric magnitude: 3 beats 2, 2 beats 1, and 1 beats 3. Each regular value SHALL beat flag value 0.

#### Scenario: Cyclic comparison
- WHEN two differently coloured regular tokens contest a square
- THEN a 3 defeats a 2
- AND a 2 defeats a 1
- AND a 1 defeats a 3

#### Scenario: Regular token defeats a flag
- GIVEN a square contains a flag and one opponent's regular token
- WHEN ownership is evaluated
- THEN the regular token's owner owns the square regardless of whether its value is 1, 2, or 3

### Requirement: Empty and single-colour square ownership

A square with no tokens on its corners SHALL be unowned. A square whose occupied corners all contain tokens of one colour SHALL belong to that colour's player, regardless of token count or whether a flag is present.

#### Scenario: Empty square
- GIVEN none of a square's four corners is occupied
- WHEN ownership is evaluated
- THEN the square is unowned

#### Scenario: One colour occupies a square
- GIVEN a square's occupied corners contain only blue tokens
- WHEN ownership is evaluated
- THEN blue owns the square

### Requirement: Contested square ownership

In a resolved position, a square containing regular tokens SHALL have its owner determined by those regular tokens, ignoring any flag. One regular token SHALL determine ownership by its colour. Two regular tokens of the same colour SHALL determine ownership by their shared colour. Two regular tokens of different colours SHALL determine ownership by cyclic strength.

Legal placement and capture resolution SHALL leave no more than two regular tokens on any square's corners, and any two such regular tokens SHALL have different values.

#### Scenario: Two opposing regular tokens
- GIVEN a square contains a red 1 and a blue 3
- WHEN ownership is evaluated
- THEN red owns the square

#### Scenario: Flag with two opposing regular tokens
- GIVEN a square contains a green flag, a red 1, and a blue 3
- WHEN ownership is evaluated
- THEN red owns the square
- AND the green flag does not affect that result

#### Scenario: Flag with two regular tokens of one colour
- GIVEN a square contains a green flag, a red 1, and a red 3
- WHEN ownership is evaluated
- THEN red owns the square

### Requirement: Ownership-based placement access

A player SHALL place a regular token only on an unoccupied intersection having at least one bordering square owned by that player in the resolved position before placement. Ownership of all bordering squares SHALL NOT be required.

#### Scenario: Initial expansion
- GIVEN red's flag is at `(0, 0)` and no regular tokens have been placed
- WHEN red chooses an intersection for their first placement
- THEN `(1, 0)`, `(0, 1)`, and `(1, 1)` satisfy the ownership and vacancy conditions
- AND `(0, 0)` is unavailable because the flag occupies it
- AND intersections outside red's flag square do not satisfy the ownership condition

#### Scenario: Mixed bordering ownership
- GIVEN an empty intersection borders one red square and one blue square
- WHEN red attempts to place there
- THEN the blue square does not prevent placement
- AND the placement must still satisfy the value restriction

### Requirement: Choosing a placement value

For each placement, the active player SHALL choose 1, 2, or 3 rather than roll randomly. The chosen value SHALL NOT equal the value of any existing regular token on any corner of any square bordering the destination intersection.

This restriction SHALL apply regardless of the existing tokens' colours or who owns the bordering squares. Flags SHALL NOT exclude any regular value.

#### Scenario: Matching value on a shared square
- GIVEN an otherwise eligible destination borders a square containing a blue 2
- WHEN red attempts to place a 2 at that destination
- THEN the placement is illegal

#### Scenario: Restrictions combine across squares
- GIVEN an otherwise eligible destination borders squares collectively containing values 1, 2, and 3
- WHEN the player checks available values
- THEN no value is legal at that destination

#### Scenario: Choosing freely beside a flag
- GIVEN an otherwise eligible destination has no regular tokens on the corners of its bordering squares
- WHEN the player chooses a value
- THEN 1, 2, and 3 are all permitted

### Requirement: Placement validation uses the pre-placement position

The game SHALL validate reserve availability, destination vacancy, ownership access, and value restrictions before changing the board. A placement SHALL NOT become legal merely because its anticipated captures would create access or remove a conflicting value.

An invalid action SHALL be rejected with a reason and SHALL leave the board, reserves, active player, and consecutive-pass count unchanged.

#### Scenario: Prospective ownership cannot authorize placement
- GIVEN no square bordering an empty destination belongs to red
- WHEN red proposes a token that would win ownership of one of those squares
- THEN the placement is rejected because red lacks ownership access before placement

### Requirement: Capture trigger and target

After a legal placement, the game SHALL inspect each square bordering the new token's intersection. If that square contained exactly two regular tokens immediately before placement, the existing regular token whose value beats the newly placed value SHALL be captured.

The game SHALL capture that token regardless of its colour, including when it belongs to the active player. A flag SHALL NOT count toward the two-regular-token trigger and SHALL NOT be a capture target.

#### Scenario: Third regular token removes its predator
- GIVEN a bordering square contains an existing red 1 and blue 2
- WHEN a legal green 3 is placed on another corner
- THEN the existing red 1 is captured because 1 beats 3
- AND the blue 2 and new green 3 remain unless the blue 2 is independently captured through another bordering square

#### Scenario: Capturing one's own token
- GIVEN a bordering square contains an existing red 1 and blue 2
- WHEN red legally places a 3 on another corner
- THEN the existing red 1 is captured despite belonging to red

#### Scenario: Flag does not satisfy the trigger
- GIVEN a bordering square contains a green flag and a red 1, but no second regular token
- WHEN blue legally places a 3 on another corner
- THEN that square triggers no capture
- AND the green flag, red 1, and blue 3 remain unless the red 1 is independently captured through another bordering square

### Requirement: Simultaneous capture resolution

The game SHALL identify all capture targets from a single snapshot containing the new token and all pre-existing tokens before any removals. It SHALL then remove the union of those targets simultaneously, removing each physical token at most once.

Removal SHALL affect every square sharing that token's intersection. The game SHALL recalculate ownership for all affected squares after all removals, before checking victory. Token removal alone SHALL NOT initiate another capture wave: the capture trigger is placement of the new token.

#### Scenario: Shared target captured only once
- GIVEN the same existing token is a capture target through two bordering squares
- WHEN captures resolve
- THEN that token is removed once and returned to its owner's reserve once

#### Scenario: Independent captures use the same snapshot
- GIVEN two bordering squares each contain two pre-existing regular tokens
- AND each square identifies a different capture target
- WHEN captures resolve
- THEN both targets are removed even if removing one first would have reduced the other square's regular-token count

#### Scenario: Removal changes a non-bordering square
- GIVEN a captured token also occupied a corner of a square not bordering the new token
- WHEN the captured token is removed
- THEN ownership of that other square is recalculated too
- AND no additional capture is triggered solely by that recalculation

### Requirement: Captured tokens return to reserve

Every captured regular token SHALL immediately return to its owner's reserve and become available for a future turn. Its owner SHALL choose its value afresh when placing it again.

#### Scenario: Returning to play after an empty reserve
- GIVEN blue has no regular tokens in reserve
- WHEN a blue regular token is captured
- THEN blue has one token in reserve
- AND blue must place a token on their next turn if any legal placement exists

### Requirement: Mandatory placement or forced pass

On their turn, a player with a regular token in reserve and at least one legal destination-value combination SHALL place exactly one token. A player with no reserve tokens, or with no legal placement for any reserve token, SHALL pass.

A player SHALL NOT voluntarily pass when a legal placement exists. Passing SHALL NOT eliminate a player or prevent them from placing on a later turn.

#### Scenario: Reserve available but no legal move
- GIVEN red has tokens in reserve
- AND every destination-value combination is illegal
- WHEN red's turn occurs
- THEN red passes

#### Scenario: Empty reserve
- GIVEN red has no tokens in reserve
- WHEN red's turn occurs
- THEN red passes

#### Scenario: A previously blocked player can play again
- GIVEN red previously passed because no legal placement existed
- AND later placements or captures make a legal placement available
- AND red has a token in reserve
- WHEN red's next turn occurs
- THEN red must place a token

### Requirement: Flag-control victory

After a placement and simultaneous capture resolution, any player owning another player's flag square SHALL qualify for flag-control victory. The flag SHALL remain on the board; control of its square, not removal of the flag, determines victory.

If the active player qualifies, they SHALL be the sole winner. Otherwise, all qualifying players SHALL share victory. Flag-control victory SHALL take priority over territory-based victory on the same turn.

#### Scenario: Active player captures an enemy flag square
- GIVEN a resolved placement gives red ownership of blue's flag square
- AND red is the active player
- WHEN victory is checked
- THEN red wins alone
- AND blue's flag remains at its corner

#### Scenario: Active player takes priority over another qualifier
- GIVEN a resolved placement makes both the active player and another player own enemy flag squares
- WHEN victory is checked
- THEN the active player wins alone

#### Scenario: Several non-active players qualify
- GIVEN green is the active player and owns no enemy flag square
- AND the resolved placement causes red and blue each to own an enemy flag square
- WHEN victory is checked
- THEN red and blue share victory

#### Scenario: Flag control takes priority over complete deployment
- GIVEN a resolved placement leaves every reserve empty
- AND red qualifies for flag-control victory
- AND blue has the highest territory score but does not qualify for flag-control victory
- WHEN victory is checked
- THEN flag-control rules determine the winner rather than territory scores

### Requirement: Complete-deployment ending

If no flag-control victory occurs and all four players have all ten regular tokens on the board in the resolved position, the game SHALL end immediately using territory scoring. It SHALL NOT wait for additional passing turns or use the duration of a player's inability to play.

#### Scenario: Final reserve token is deployed
- GIVEN exactly one regular token remains in any reserve
- WHEN that token is placed legally and no token is captured
- AND nobody qualifies for flag-control victory
- THEN the game ends using territory scoring

#### Scenario: A capture prevents complete deployment
- GIVEN exactly one regular token remains in any reserve
- WHEN that token is placed legally and an existing token is captured
- AND nobody qualifies for flag-control victory
- THEN the returned token means complete deployment has not occurred
- AND the game continues

### Requirement: Stalemate ending

The game SHALL track consecutive forced passing turns. A completed legal placement SHALL reset that count to zero. If all four players pass consecutively, the game SHALL end using territory scoring, even if some reserves are nonempty.

#### Scenario: Four consecutive passes
- GIVEN the last three players have passed consecutively
- WHEN the fourth player also must pass
- THEN the game ends using territory scoring

#### Scenario: Placement interrupts a passing sequence
- GIVEN three consecutive turns have been passes
- WHEN the next player legally places a token without ending the game
- THEN the consecutive-pass count becomes zero

### Requirement: Territory scoring and shared victory

For either complete deployment or stalemate, each player SHALL score one point for each square they own in the final resolved position. Unowned squares SHALL award no points. Every square SHALL contribute to at most one player's score. All players tied for the highest score SHALL share victory.

Flag squares SHALL count like other squares; flags and regular tokens SHALL NOT independently contribute points.

#### Scenario: Unique territory leader
- GIVEN territory scores are red 18, blue 16, green 14, and yellow 12
- WHEN the game ends through complete deployment or stalemate
- THEN red wins alone

#### Scenario: Tied territory leaders
- GIVEN territory scores are red 18, blue 18, green 14, and yellow 10
- WHEN the game ends through complete deployment or stalemate
- THEN red and blue share victory

### Requirement: Final game state

Once a victory condition ends the game, the game SHALL preserve the final resolved position, ending reason, and winner or winners. It SHALL NOT accept further placements or advance to another turn.

#### Scenario: Action after game end
- GIVEN the game has ended
- WHEN a player attempts another placement
- THEN the action is rejected because the game is over
- AND the final position and result remain unchanged
